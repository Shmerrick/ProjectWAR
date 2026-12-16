using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Niflib;
using Niflib.Extensions;

namespace LosBuilder.Generation
{
    /// <summary>The collision a fixture contributes: static triangles and one triangle set per door.</summary>
    internal sealed class FixtureMesh
    {
        public TriangleCollection Static { get; set; }

        /// <summary>Door number (1-8) to every triangle of that door node, ordered by number.</summary>
        public SortedDictionary<int, TriangleCollection> Doors { get; set; }

        public FixtureMesh()
        {
            Doors = new SortedDictionary<int, TriangleCollection>();
        }

        public bool IsEmpty
        {
            get { return Parts().All(part => part.Indices == null || part.Indices.Length == 0); }
        }

        public IEnumerable<TriangleCollection> Parts()
        {
            yield return Static;
            foreach (TriangleCollection door in Doors.Values)
                yield return door;
        }
    }

    /// <summary>
    /// Chooses the collision geometry of a client fixture NIF by its authored node names.
    ///
    /// Mythic's fixture NIFs keep collision hulls under a node named <c>collidee</c>, next to a
    /// <c>visible</c> branch. Static collision is every shape under <c>collidee</c> except a
    /// subtree named exactly <c>nopick</c> and except door nodes (or_torch01's <c>nopick01</c>
    /// hull does collide). A node named <c>door001</c>-<c>door008</c> is door n: all of its shapes,
    /// hull and visible leaves alike, become surface n, which the runtime hides while the door is
    /// open. Higher numbers stay closed and their hulls fold into the static collision; no DoorId
    /// in the world database names one. A NIF without <c>collidee</c> has no collision, and its
    /// visible mesh is never substituted.
    ///
    /// Over all 223 zones these rules reproduce every fixture and door surface of the prebuilt
    /// OCC files apart from documented differences: see docs/los/README.md, "Collision selection".
    /// </summary>
    internal static class CollisionSelector
    {
        private const int MaxDoorSurface = 8;
        private const int MaxDepth = 64;
        private static readonly Regex DoorName = new Regex(@"^door(\d{3})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static FixtureMesh Select(NiFile file)
        {
            if (file == null)
                throw new ArgumentNullException("file");

            FixtureMesh result = new FixtureMesh { Static = Empty() };
            foreach (NiRef<NiObject> rootReference in file.Footer.RootNodes)
            {
                NiAVObject root = rootReference.Object as NiAVObject;
                if (root != null)
                    Walk(root, result, false, false, 0);
            }
            return result;
        }

        private static void Walk(NiAVObject node, FixtureMesh result, bool inCollidee, bool inNopick, int depth)
        {
            if (depth > MaxDepth)
                throw new InvalidOperationException("NIF node tree deeper than " + MaxDepth + " levels.");

            string name = node.Name != null && node.Name.Value != null ? node.Name.Value : string.Empty;
            Match door = DoorName.Match(name);
            int doorNumber;
            if (door.Success && int.TryParse(door.Groups[1].Value, out doorNumber)
                && doorNumber >= 1 && doorNumber <= MaxDoorSurface)
            {
                TriangleCollection doorTriangles = Empty();
                CollectAll(node, ref doorTriangles, depth + 1);
                TriangleCollection existing;
                if (result.Doors.TryGetValue(doorNumber, out existing))
                {
                    TriangleCollection combined;
                    TriangleWalker.Concat(ref existing, ref doorTriangles, out combined);
                    doorTriangles = combined;
                }
                result.Doors[doorNumber] = doorTriangles;
                return;
            }

            if (string.Equals(name, "collidee", StringComparison.OrdinalIgnoreCase))
                inCollidee = true;
            if (string.Equals(name, "nopick", StringComparison.OrdinalIgnoreCase))
                inNopick = true;

            NiTriBasedGeometry geometry = node as NiTriBasedGeometry;
            if (geometry != null && inCollidee && !inNopick)
            {
                TriangleCollection staticTriangles = result.Static;
                Append(ref staticTriangles, geometry);
                result.Static = staticTriangles;
            }

            foreach (NiAVObject child in Children(node))
                Walk(child, result, inCollidee, inNopick, depth + 1);
        }

        private static void CollectAll(NiAVObject node, ref TriangleCollection triangles, int depth)
        {
            if (depth > MaxDepth)
                throw new InvalidOperationException("NIF node tree deeper than " + MaxDepth + " levels.");

            NiTriBasedGeometry geometry = node as NiTriBasedGeometry;
            if (geometry != null)
                Append(ref triangles, geometry);
            foreach (NiAVObject child in Children(node))
                CollectAll(child, ref triangles, depth + 1);
        }

        private static IEnumerable<NiAVObject> Children(NiAVObject node)
        {
            NiLODNode lod = node as NiLODNode;
            if (lod != null)
                return lod.GetChildrenFromLOD(0f).Cast<NiAVObject>();
            NiNode parent = node as NiNode;
            return parent != null ? parent.GetChildren() : Enumerable.Empty<NiAVObject>();
        }

        private static void Append(ref TriangleCollection triangles, NiTriBasedGeometry geometry)
        {
            TriangleCollection shape = geometry.GetTrianglesFromGeometry();
            TriangleCollection combined;
            TriangleWalker.Concat(ref triangles, ref shape, out combined);
            triangles = combined;
        }

        private static TriangleCollection Empty()
        {
            return new TriangleCollection { Vertices = new Vector3[0], Indices = new TriangleIndex[0] };
        }
    }
}
