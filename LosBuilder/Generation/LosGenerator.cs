using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Niflib;
using Niflib.Extensions;

namespace LosBuilder.Generation
{
    internal sealed class LosGenerator
    {
        private readonly Action<string> _info;
        private readonly Action<string> _error;

        public LosGenerator(Action<string> info, Action<string> error)
        {
            _info = info;
            _error = error;
        }

        public bool Generate(BuildOptions options)
        {
            string figleafPath = Path.Combine(options.InputRoot, "assetdb", "figleaf.db");
            string assetDbRoot = Path.Combine(options.InputRoot, "assetdb");
            string zonesRoot = Path.Combine(options.InputRoot, "zones");

            if (!File.Exists(figleafPath))
                throw new FileNotFoundException("figleaf.db not found", figleafPath);
            if (!Directory.Exists(assetDbRoot))
                throw new DirectoryNotFoundException("assetdb folder not found: " + assetDbRoot);
            if (!Directory.Exists(zonesRoot))
                throw new DirectoryNotFoundException("zones folder not found: " + zonesRoot);

            FigleafMetadataReader figleaf = FigleafMetadataReader.Load(figleafPath);
            AssetIndex assetIndex = AssetIndex.Build(assetDbRoot, _info);
            List<int> targetZones = options.GenerateAllZones
                ? figleaf.Zones.Keys.OrderBy(x => x).ToList()
                : options.ZoneIds.Distinct().OrderBy(x => x).ToList();

            Directory.CreateDirectory(options.OutputRoot);

            List<int> failures = new List<int>();
            int generated = 0;
            int missing = 0;
            Dictionary<string, FixtureMesh> meshCache = new Dictionary<string, FixtureMesh>(StringComparer.OrdinalIgnoreCase);

            foreach (int zoneId in targetZones)
            {
                string zoneFolder = Path.Combine(zonesRoot, "zone" + zoneId.ToString("D3"));
                if (options.GenerateAllZones && !Directory.Exists(zoneFolder))
                {
                    _info("Skipping zone " + zoneId + ": missing source folder " + zoneFolder);
                    missing++;
                    continue;
                }

                if (!TryGenerateZone(zoneId, zonesRoot, options, figleaf, assetIndex, meshCache))
                    failures.Add(zoneId);
                else
                    generated++;
            }

            _info("LOS coverage: " + generated + " generated, " + failures.Count + " failed, "
                + missing + " missing source folder(s), " + targetZones.Count + " requested.");
            if (failures.Count == 0)
            {
                return missing == 0;
            }

            _error("LOS generation failed for zone(s): " + string.Join(", ", failures));
            return false;
        }

        private bool TryGenerateZone(
            int zoneId,
            string zonesRoot,
            BuildOptions options,
            FigleafMetadataReader figleaf,
            AssetIndex assetIndex,
            Dictionary<string, FixtureMesh> meshCache)
        {
            try
            {
                string outputPath = Path.Combine(options.OutputRoot, zoneId + ".bin");
                if (File.Exists(outputPath) && !options.Overwrite)
                    throw new IOException("Output already exists; use --overwrite to replace it: " + outputPath);

                ZoneMetadata metadata;
                if (!figleaf.Zones.TryGetValue(zoneId, out metadata))
                {
                    _error("Skipping zone " + zoneId + ": no figleaf region metadata.");
                    return false;
                }

                string zoneFolder = Path.Combine(zonesRoot, "zone" + zoneId.ToString("D3"));
                if (!Directory.Exists(zoneFolder))
                {
                    _error("Skipping zone " + zoneId + ": missing source folder " + zoneFolder);
                    return false;
                }

                TerrainData terrain = TerrainRasterReader.Load(zoneFolder);
                Dictionary<int, ZoneNifRecord> zoneNifs = CsvReaders.ReadZoneNifs(zoneFolder);
                List<ZoneFixtureRecord> fixtures = CsvReaders.ReadFixtures(zoneFolder);
                List<WaterBodySource> waterBodies = WaterXmlReader.Load(zoneFolder);

                GeometryChunkData collision = BuildCollisionGeometry(zoneId, zoneNifs, fixtures, figleaf, assetIndex, meshCache);
                GeometryChunkData water = BuildWaterGeometry(waterBodies);

                OccWriter.Write(outputPath, metadata, terrain, collision, water, zoneNifs.Count, fixtures.Count, options.Overwrite);

                _info("Generated zone " + zoneId + " to " + outputPath
                    + " [terrain=" + terrain.Width + "x" + terrain.Height
                    + ", collisionTris=" + collision.Triangles.Count
                    + ", waterTris=" + water.Triangles.Count + "]");
                return true;
            }
            catch (Exception ex)
            {
                _error("Zone " + zoneId + " failed: " + ex);
                return false;
            }
        }

        private GeometryChunkData BuildCollisionGeometry(
            int zoneId,
            Dictionary<int, ZoneNifRecord> zoneNifs,
            List<ZoneFixtureRecord> fixtures,
            FigleafMetadataReader figleaf,
            AssetIndex assetIndex,
            Dictionary<string, FixtureMesh> meshCache)
        {
            GeometryChunkData geometry = new GeometryChunkData();
            HashSet<int> usedIds = new HashSet<int>();

            foreach (ZoneFixtureRecord fixture in fixtures.OrderBy(x => x.UniqueId))
            {
                if (!IsCollidableFixture(fixture, zoneNifs))
                    continue;

                // A fixture whose NIF the client does not have cannot be drawn or collided with by the
                // client either, so it contributes nothing. Report it; never substitute another mesh.
                ZoneNifRecord zoneNif;
                if (!zoneNifs.TryGetValue(fixture.NifId, out zoneNif))
                {
                    _info("Zone " + zoneId + " fixture " + fixture.UniqueId + ": skipped, nifs.csv has no NIF id " + fixture.NifId + ".");
                    continue;
                }

                FigleafFixtureRecord figleafFixture;
                figleaf.FixtureBySource.TryGetValue(AssetIndex.NormalizeLookupKey(zoneNif.FileName), out figleafFixture);

                string collisionSourceName = figleafFixture != null ? figleafFixture.CollisionSourceName : null;
                string meshPath;
                if (!assetIndex.TryResolve(zoneNif.FileName, collisionSourceName, out meshPath))
                {
                    _info("Zone " + zoneId + " fixture " + fixture.UniqueId + ": skipped, the client has no "
                        + (collisionSourceName ?? zoneNif.FileName) + ".");
                    continue;
                }

                // figleaf.db can name a separate collision model (or_hut01 -> or_hut01_collision). Its
                // hulls replace the static collision, but those models carry no door nodes: the doors
                // still animate on the source model, so their surfaces are taken from it.
                string sourcePath;
                bool redirected = assetIndex.TryResolve(zoneNif.FileName, null, out sourcePath)
                    && !string.Equals(sourcePath, meshPath, StringComparison.OrdinalIgnoreCase);

                FixtureMesh mesh;
                try
                {
                    mesh = LoadMesh(meshPath, meshCache);
                    if (redirected)
                    {
                        FixtureMesh source = LoadMesh(sourcePath, meshCache);
                        mesh = new FixtureMesh { Static = mesh.Static, Doors = mesh.Doors.Count > 0 ? mesh.Doors : source.Doors };
                    }
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        "Unable to load mesh '" + meshPath + "' for fixture " + fixture.UniqueId
                        + " source '" + zoneNif.FileName + "'"
                        + (string.IsNullOrWhiteSpace(collisionSourceName) ? string.Empty : " collision '" + collisionSourceName + "'")
                        + ": " + ex.Message,
                        ex);
                }

                if (mesh.IsEmpty)
                    continue;

                Quaternion rotation = BuildFixtureRotation(fixture, zoneNif);
                float scale = fixture.ScalePercent <= 0f ? 1f : fixture.ScalePercent / 100f;
                Vector3 translation = new Vector3(fixture.X, fixture.Y, fixture.Z);
                int fixtureId = fixture.UniqueId & 0xFFFFFF;

                // Static collision first, then each door as its own surface: the runtime opens door n
                // by hiding the triangles tagged (n << 24) | fixture id (ZoneManager::SetFixtureVisible).
                AppendPart(geometry, mesh.Static, rotation, scale, translation, fixtureId, usedIds);
                foreach (KeyValuePair<int, TriangleCollection> door in mesh.Doors)
                    AppendPart(geometry, door.Value, rotation, scale, translation, (door.Key << 24) | fixtureId, usedIds);

            }

            geometry.FixtureCount = usedIds.Count;
            return geometry;
        }

        private static GeometryChunkData BuildWaterGeometry(List<WaterBodySource> waterBodies)
        {
            GeometryChunkData geometry = new GeometryChunkData();
            int fixtureCount = 0;

            foreach (WaterBodySource body in waterBodies)
            {
                if (body.PointPairs.Count < 2)
                    continue;

                int baseVertexIndex = geometry.Vertices.Count;
                for (int i = 0; i < body.PointPairs.Count; i++)
                {
                    WaterPointPair pair = body.PointPairs[i];
                    geometry.Vertices.Add(new Vector3(65535f - pair.Left.X, pair.Left.Y, body.Height));
                    geometry.Vertices.Add(new Vector3(65535f - pair.Right.X, pair.Right.Y, body.Height));
                }

                int uniqueId = (body.SurfaceType << 24) | ((0xFFFF + body.Id) & 0xFFFFFF);
                for (int pairIndex = 0; pairIndex < body.PointPairs.Count - 1; pairIndex++)
                {
                    int left0 = baseVertexIndex + (pairIndex * 2);
                    int right0 = left0 + 1;
                    int left1 = left0 + 2;
                    int right1 = left0 + 3;

                    geometry.Triangles.Add(new OccTriangle
                    {
                        I0 = left0,
                        I1 = right0,
                        I2 = right1,
                        UniqueId = uniqueId
                    });
                    geometry.Triangles.Add(new OccTriangle
                    {
                        I0 = left0,
                        I1 = left1,
                        I2 = right1,
                        UniqueId = uniqueId
                    });
                }

                fixtureCount++;
            }

            geometry.FixtureCount = fixtureCount;
            return geometry;
        }

        private static FixtureMesh LoadMesh(string meshPath, Dictionary<string, FixtureMesh> meshCache)
        {
            FixtureMesh cached;
            if (meshCache.TryGetValue(meshPath, out cached))
                return cached;

            using (FileStream stream = File.OpenRead(meshPath))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                NiFile file = NiFile.ReadStaticGeometry(reader);
                FixtureMesh result = CollisionSelector.Select(file);
                foreach (TriangleCollection part in result.Parts())
                {
                    foreach (TriangleIndex triangle in part.Indices)
                    {
                        if (triangle.A >= part.Vertices.Length || triangle.B >= part.Vertices.Length || triangle.C >= part.Vertices.Length)
                            throw new InvalidDataException("NIF triangle index exceeds the vertex array: " + meshPath);
                    }
                }
                meshCache[meshPath] = result;
                return result;
            }
        }

        /// <summary>
        /// A fixture collides when its own fixtures.csv Collide value is non-zero; the NIF row's
        /// value is only a default, and 213 deployed fixtures set 0 over a non-zero default.
        /// Effect models (vfx_*) never collide, although some carry placeholder collision boxes.
        /// Over the 249 prebuilt OCC files this reproduces every inclusion and exclusion.
        /// </summary>
        private static bool IsCollidableFixture(ZoneFixtureRecord fixture, Dictionary<int, ZoneNifRecord> zoneNifs)
        {
            if (fixture.Collide == 0)
                return false;

            ZoneNifRecord zoneNif;
            return !zoneNifs.TryGetValue(fixture.NifId, out zoneNif)
                || !zoneNif.FileName.StartsWith("vfx", StringComparison.OrdinalIgnoreCase);
        }

        private static void AppendPart(GeometryChunkData geometry, TriangleCollection part, Quaternion rotation,
            float scale, Vector3 translation, int uniqueId, HashSet<int> usedIds)
        {
            if (part.Indices == null || part.Indices.Length == 0)
                return;

            int baseVertexIndex = geometry.Vertices.Count;
            for (int i = 0; i < part.Vertices.Length; i++)
            {
                Vector3 rotated = Vector3.Transform(part.Vertices[i] * scale, rotation);
                // NIF space and zone space differ in the handedness of Y: mirror after rotating.
                Vector3 world = new Vector3(rotated.X, -rotated.Y, rotated.Z) + translation;
                geometry.Vertices.Add(new Vector3(65535f - world.X, world.Y, world.Z));
            }

            foreach (TriangleIndex triangle in part.Indices)
            {
                geometry.Triangles.Add(new OccTriangle
                {
                    I0 = baseVertexIndex + (int)triangle.A,
                    I1 = baseVertexIndex + (int)triangle.B,
                    I2 = baseVertexIndex + (int)triangle.C,
                    UniqueId = uniqueId
                });
            }
            usedIds.Add(uniqueId);
        }

        /// <summary>
        /// Rotation of a fixture's mesh before the Y mirror in <see cref="AppendPart"/>.
        /// fixtures.csv states the 3D axis with X in the client's mirrored frame, so X is negated
        /// here. Together with the mirror this reproduces every fixed-orientation fixture in the
        /// prebuilt OCC files exactly (zone 1: 2,923 of 2,923 matched; 1,209 of them on tilted
        /// axes), and Bastion Stair creature positions from the live-server captures stand on it.
        ///
        /// A NIF whose nifs.csv MinAngle equals a non-zero MaxAngle has a fixed heading that the
        /// instance rows do not include; it turns the model before the instance rotation. Only
        /// 296 client fixtures use one (Bastion Stair's 112 em_sewer_candles at 334 among them),
        /// and the prebuilt files turn every one of those candles by it. A range (MinAngle below
        /// MaxAngle) is already resolved into the instance's own angle and adds nothing.
        /// See docs/los/README.md, "Fixture orientation".
        /// </summary>
        private static Quaternion BuildFixtureRotation(ZoneFixtureRecord fixture, ZoneNifRecord nif)
        {
            Quaternion instance = Quaternion.Identity;
            Vector3 axis = new Vector3(-fixture.AxisX, fixture.AxisY, fixture.AxisZ);
            if (axis.LengthSquared() > 0.000001f && Math.Abs(fixture.AxisAngleRadians) > 0.000001f)
                instance = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), fixture.AxisAngleRadians);
            else if (fixture.A != 0)
                instance = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)(-fixture.A * Math.PI / 180.0));

            if (nif == null || nif.MinAngle != nif.MaxAngle || nif.MinAngle == 0)
                return instance;

            Quaternion fixedHeading = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)(nif.MinAngle * Math.PI / 180.0));
            return Quaternion.Concatenate(fixedHeading, instance);
        }
    }
}
