using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace LosBuilder.Generation
{
    internal static class OccWriter
    {
        public static void Write(
            string outputPath,
            ZoneMetadata metadata,
            TerrainData terrain,
            GeometryChunkData collision,
            GeometryChunkData water,
            int zoneNifCount,
            int zoneFixtureCount,
            bool overwrite)
        {
            ValidateGeometry(collision);
            if (water != null)
                ValidateGeometry(water);
            if (File.Exists(outputPath) && !overwrite)
                throw new IOException("Output already exists: " + outputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            string temporaryPath = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                WriteFile(temporaryPath, metadata, terrain, collision, water, zoneNifCount, zoneFixtureCount);
                if (overwrite && File.Exists(outputPath))
                    File.Replace(temporaryPath, outputPath, null);
                else
                    File.Move(temporaryPath, outputPath);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private static void WriteFile(string outputPath, ZoneMetadata metadata, TerrainData terrain,
            GeometryChunkData collision, GeometryChunkData water, int zoneNifCount, int zoneFixtureCount)
        {
            using (FileStream stream = File.Create(outputPath))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write((byte)'O');
                writer.Write((byte)'C');
                writer.Write((byte)'C');
                writer.Write((byte)3);
                writer.Write((byte)16);
                writer.Write(new byte[11]);

                WriteChunk(writer, 7, payload =>
                {
                    payload.Write(metadata.RegionId);
                    payload.Write(1);
                    payload.Write(metadata.ZoneId);
                    payload.Write(metadata.OffsetX);
                    payload.Write(metadata.OffsetY);
                    payload.Write(zoneNifCount);
                    payload.Write(zoneFixtureCount);
                });

                WriteChunk(writer, 4, payload =>
                {
                    payload.Write(metadata.RegionId);
                    payload.Write(metadata.ZoneId);
                    payload.Write(terrain.Width);
                    payload.Write(terrain.Height);
                    payload.Write(terrain.HoleWidth);
                    payload.Write(terrain.HoleHeight);

                    foreach (ushort value in terrain.HeightMap)
                        payload.Write(value);

                    payload.Write(terrain.HoleMap);
                });

                WriteGeometryChunk(writer, 5, metadata, collision);

                if (water != null && water.Triangles.Count > 0)
                    WriteGeometryChunk(writer, 8, metadata, water);
            }
        }

        private static void ValidateGeometry(GeometryChunkData geometry)
        {
            foreach (Vector3 vertex in geometry.Vertices)
            {
                if (!IsFinite(vertex.X) || !IsFinite(vertex.Y) || !IsFinite(vertex.Z))
                    throw new InvalidDataException("Cannot write a non-finite LOS vertex.");
            }
            foreach (OccTriangle triangle in geometry.Triangles)
            {
                if (triangle.I0 < 0 || triangle.I0 >= geometry.Vertices.Count
                    || triangle.I1 < 0 || triangle.I1 >= geometry.Vertices.Count
                    || triangle.I2 < 0 || triangle.I2 >= geometry.Vertices.Count)
                    throw new InvalidDataException("Cannot write an out-of-range LOS triangle index.");
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void WriteGeometryChunk(BinaryWriter writer, int chunkType, ZoneMetadata metadata, GeometryChunkData geometry)
        {
            WriteChunk(writer, chunkType, payload =>
            {
                payload.Write(metadata.RegionId);
                payload.Write(metadata.ZoneId);
                payload.Write(geometry.Vertices.Count);

                foreach (Vector3 vertex in geometry.Vertices)
                {
                    payload.Write(vertex.X);
                    payload.Write(vertex.Y);
                    payload.Write(vertex.Z);
                }

                payload.Write(geometry.FixtureCount);
                payload.Write(geometry.Triangles.Count);
                payload.Write(4);

                foreach (OccTriangle triangle in geometry.Triangles)
                {
                    payload.Write(triangle.I0);
                    payload.Write(triangle.I1);
                    payload.Write(triangle.I2);
                    payload.Write(triangle.UniqueId);
                }
            });
        }

        private static void WriteChunk(BinaryWriter writer, int chunkType, System.Action<BinaryWriter> writePayload)
        {
            using (MemoryStream memoryStream = new MemoryStream())
            using (BinaryWriter payloadWriter = new BinaryWriter(memoryStream))
            {
                writePayload(payloadWriter);
                payloadWriter.Flush();

                writer.Write(chunkType);
                writer.Write((int)memoryStream.Length);
                writer.Write(memoryStream.ToArray());
            }
        }
    }
}
