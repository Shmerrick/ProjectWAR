using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using LosBuilder.Generation;
using Niflib;
using Niflib.Extensions;

// Isolated generator checks. Client assets are read-only; all mutations below
// are disposable test inputs, never replacement game data.
internal static class LosBuilderChecks
{
    private static int _checks;

    private static int Main(string[] args)
    {
        try
        {
            string source = args[0];
            string scratch = args[1];
            Directory.CreateDirectory(scratch);
            CheckOptions();
            CheckWriter(scratch);
            CheckWater(scratch);
            CheckCsv(scratch);
            CheckAssetNames(scratch);
            string sample = Path.Combine(source, "fixtures", "fi.0.0.or_pvp_banner01.nif");
            CheckNifFailures(sample);
            CheckTransforms(sample);
            CheckCollisionSelection(Path.Combine(source, "fixtures"));
            int files = 0;
            int geometry = 0;
            int doorShapes = 0;
            foreach (string path in Directory.EnumerateFiles(source, "*.nif", SearchOption.AllDirectories))
            {
                try
                {
                    NiFile file = ReadNif(File.ReadAllBytes(path));
                    foreach (NiTriBasedGeometry shape in file.ObjectsByRef.Values.OfType<NiTriBasedGeometry>())
                    {
                        TriangleCollection mesh = shape.GetTrianglesFromGeometry();
                        foreach (TriangleIndex triangle in mesh.Indices)
                            Require(triangle.A < mesh.Vertices.Length && triangle.B < mesh.Vertices.Length
                                && triangle.C < mesh.Vertices.Length, "NIF triangle indices");
                        foreach (Vector3 vertex in mesh.Vertices)
                            Require(Finite(vertex.X) && Finite(vertex.Y) && Finite(vertex.Z), "NIF world vertices");
                        geometry++;
                    }
                    FixtureMesh selected = CollisionSelector.Select(file);
                    foreach (KeyValuePair<int, TriangleCollection> door in selected.Doors)
                        Require(door.Key >= 1 && door.Key <= 8, "door surfaces are numbered 1-8");
                    doorShapes += selected.Doors.Count;
                    files++;
                }
                catch (Exception ex) { throw new InvalidDataException(path + ": " + ex.Message, ex); }
            }
            Require(files > 0 && geometry > 0 && doorShapes > 0, "nonempty source corpus");
            Console.WriteLine("PASS: " + files + " client NIFs, " + geometry + " triangle shapes, " + doorShapes
                + " door surfaces; " + _checks + " assertions.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static NiFile ReadNif(byte[] bytes)
    {
        using (MemoryStream stream = new MemoryStream(bytes, false))
        using (BinaryReader reader = new BinaryReader(stream))
            return NiFile.ReadStaticGeometry(reader);
    }

    private static void CheckOptions()
    {
        BuildOptions options;
        string error;
        string[] args = { "generate", "--input-root", ".", "--output-root", "." };
        Require(BuildOptions.TryParse(args, out options, out error) && !options.Overwrite, "overwrite defaults off");
        Require(BuildOptions.TryParse(args.Concat(new[] { "--overwrite" }).ToArray(), out options, out error)
            && options.Overwrite, "explicit overwrite");
    }

    private static void CheckWriter(string scratch)
    {
        string path = Path.Combine(scratch, "atomic.bin");
        byte[] previous = { 1, 2, 3, 4 };
        File.WriteAllBytes(path, previous);
        ZoneMetadata metadata = new ZoneMetadata { RegionId = 1, ZoneId = 1 };
        TerrainData terrain = new TerrainData { Width = 2, Height = 2, HeightMap = new ushort[4], HoleMap = new byte[0] };
        GeometryChunkData mesh = new GeometryChunkData();
        Reject(() => OccWriter.Write(path, metadata, terrain, mesh, null, 0, 0, false), "overwrite protection");
        mesh.Triangles.Add(new OccTriangle { I0 = 8 });
        Reject(() => OccWriter.Write(path, metadata, terrain, mesh, null, 0, 0, true), "invalid triangle");
        Require(File.ReadAllBytes(path).SequenceEqual(previous), "failed generation preserves existing output");
        mesh.Triangles.Clear();
        mesh.Vertices.Add(new Vector3(float.NaN, 0, 0));
        Reject(() => OccWriter.Write(path, metadata, terrain, mesh, null, 0, 0, true), "non-finite vertex");
        mesh.Vertices.Clear();
        OccWriter.Write(path, metadata, terrain, mesh, null, 0, 0, true);
        Require(OccReader.Read(path).Collision.TriangleCount == 0, "empty collision output");
        Require(!Directory.EnumerateFiles(scratch, "*.tmp").Any(), "temporary output cleanup");
        Require(OccInspector.Compare(path, path, _ => { }), "identical comparison succeeds");
        string other = Path.Combine(scratch, "different.bin");
        metadata.OffsetX = 8192;
        OccWriter.Write(other, metadata, terrain, mesh, null, 0, 0, true);
        Require(!OccInspector.Compare(path, other, _ => { }), "different comparison fails");
    }

    private static void CheckWater(string scratch)
    {
        string folder = Path.Combine(scratch, "water");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "water.xml");
        if (File.Exists(path)) File.Delete(path);
        Reject(() => WaterXmlReader.Load(folder), "missing water source");
        File.WriteAllText(path, "<WaterSystem/>");
        Require(WaterXmlReader.Load(folder).Count == 0, "authored empty water");
        File.WriteAllText(path, "<WaterSystem><WaterBody height='NaN' type='test'/></WaterSystem>");
        Reject(() => WaterXmlReader.Load(folder), "non-finite water height");
        File.WriteAllText(path, "<WaterSystem><WaterBody height='-100' type='test'><ControlPoints>"
            + "<WaterBodyPointPair left='bad' right='0,0'/></ControlPoints></WaterBody></WaterSystem>");
        Reject(() => WaterXmlReader.Load(folder), "malformed water point");
    }

    private static void CheckAssetNames(string scratch)
    {
        string folder = Path.Combine(scratch, "assets");
        Directory.CreateDirectory(folder);
        string visual = Path.Combine(folder, "fi.0.0.example.nif");
        string collision = Path.Combine(folder, "fi.0.0.example_collision.nif");
        File.WriteAllBytes(visual, new byte[0]);
        File.WriteAllBytes(collision, new byte[0]);
        AssetIndex index = AssetIndex.Build(folder, _ => { });
        string resolved;
        Require(index.TryResolve("example.nif", "example_collision.nif", out resolved)
            && resolved == collision, "actual collision asset wins over visual alias");
        File.WriteAllBytes(Path.Combine(folder, "it.0.0.example.nif"), new byte[] { 7 });
        index = AssetIndex.Build(folder, _ => { });
        Reject(() => index.TryResolve("example.nif", null, out resolved), "ambiguous stripped asset name");
        Require(index.TryResolve("fi.0.0.example.nif", null, out resolved) && resolved == visual,
            "explicit typed asset name still resolves");
    }

    private static void CheckCsv(string scratch)
    {
        string folder = Path.Combine(scratch, "csv");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "fixtures.csv");
        File.WriteAllText(path, "header\nheader\n1,2,mesh,NaN,0,0,0,100,1,0,0,0,0,0,1,0,0,0,1\n");
        Reject(() => CsvReaders.ReadFixtures(folder), "non-finite fixture coordinate");
        File.WriteAllText(path, "header\nheader\n1,2,mesh\n");
        Reject(() => CsvReaders.ReadFixtures(folder), "incomplete fixture row");
    }

    private static void CheckNifFailures(string sample)
    {
        byte[] bytes = File.ReadAllBytes(sample);
        NiFile file = ReadNif(bytes);
        Require(file.ObjectsByRef.Values.OfType<NiTriBasedGeometry>().Any(), "animated client mesh retains geometry");
        Reject(() => ReadNif(bytes.Take(bytes.Length - 1).ToArray()), "truncated footer");
        byte[] malformed = (byte[])bytes.Clone();
        int binaryHeader = Array.IndexOf(malformed, (byte)10) + 1;
        // The binary prefix is version/u8-endian/u32-user/u32-block-count.
        Array.Copy(BitConverter.GetBytes(uint.MaxValue), 0, malformed, binaryHeader + 9, 4);
        Reject(() => ReadNif(malformed), "oversized block count");

        using (MemoryStream stream = new MemoryStream(bytes, false))
        using (BinaryReader reader = new BinaryReader(stream))
        {
            NiHeader header = new NiHeader(file, reader);
            long blockStart = stream.Position;
            int root = checked((int)file.Footer.RootNodes[0].RefId);
            for (int i = 0; i < root; i++) blockStart += header.BlockSizes[i];
            stream.Position = blockStart;
            new NiAVObject(file, reader);
            uint children = reader.ReadUInt32();
            Require(children > 0, "sample root has children");
            int firstChild = checked((int)stream.Position);
            malformed = (byte[])bytes.Clone();
            Array.Copy(BitConverter.GetBytes(root), 0, malformed, firstChild, 4);
            Reject(() => ReadNif(malformed), "cyclic scene reference");
            malformed = (byte[])bytes.Clone();
            Array.Copy(BitConverter.GetBytes(header.NumBlocks), 0, malformed, firstChild, 4);
            Reject(() => ReadNif(malformed), "out-of-range scene reference");
        }
    }

    private static void CheckTransforms(string sample)
    {
        NiFile file = ReadNif(File.ReadAllBytes(sample));
        NiNode[] nodes = file.ObjectsByRef.Values.OfType<NiNode>().Take(2).ToArray();
        Require(nodes.Length == 2, "transform test nodes");
        NiNode parent = nodes[0], leaf = nodes[1];
        parent.Parent = null;
        parent.Scale = 2;
        parent.Rotation = Matrix4x4.CreateRotationZ((float)(Math.PI / 2));
        parent.Translation = new Vector3(10, 20, 30);
        leaf.Parent = parent;
        leaf.Scale = 1;
        leaf.Rotation = Matrix4x4.Identity;
        leaf.Translation = new Vector3(1, 0, 0);
        Vector3 actual = Vector3.Transform(new Vector3(1, 2, 3), leaf.GetWorldMatrixFromNode());
        Require(Vector3.Distance(actual, new Vector3(6, 24, 36)) < 0.0001f, "child transform precedes parent");
    }

    // Triangle counts the prebuilt OCC files hold for these client models (docs/los/README.md,
    // "Collision selection"): each pins one rule of CollisionSelector.
    private static void CheckCollisionSelection(string fixtures)
    {
        Func<string, FixtureMesh> select = name => CollisionSelector.Select(ReadNif(File.ReadAllBytes(Path.Combine(fixtures, "fi.0.0." + name + ".nif"))));
        Func<TriangleCollection, int> count = part => part.Indices.Length;

        Require(count(select("or_hut01").Static) == 364, "static collision is every shape under collidee");
        Require(count(select("em_building_house02").Static) == 247, "a subtree named nopick is excluded");
        Require(count(select("or_torch01").Static) == 8, "only the exact name nopick excludes (nopick01 stays)");
        FixtureMesh merchant = select("em_building_merchant03");
        Require(merchant.Doors.Count == 1 && count(merchant.Doors[1]) == 222, "door001 holds its hull and visible leaves");
        FixtureMesh occluder = select("ge_occluder_rectangle01");
        Require(occluder.IsEmpty, "a NIF without collidee has no collision; its mesh is never substituted");
        Require(count(select("ge_colplane_sm").Static) == 144, "invisible collision planes collide");
    }

    private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    private static void Require(bool valid, string message)
    {
        _checks++;
        if (!valid) throw new InvalidOperationException(message);
    }
    private static void Reject(Action action, string message)
    {
        try { action(); }
        catch (InvalidDataException) { _checks++; return; }
        catch (IOException) { _checks++; return; }
        catch (NotSupportedException) { _checks++; return; }
        throw new InvalidOperationException("Did not reject " + message);
    }
}
