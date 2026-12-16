using System;
using System.Collections.Generic;
using System.IO;

namespace Niflib
{
    public partial class NiFile
    {
        private NiFile() { }

        /// <summary>
        /// Read authored static geometry from WAR's 20.3.0.9 files. Animation,
        /// materials and particle simulation are deliberately not evaluated.
        /// Block sizes isolate those payloads; required scene/data links stay strict.
        /// Evidence: WAR-RE-Toolkit/RE_FINDINGS/world/native_los_20260914.md.
        /// </summary>
        public static NiFile ReadStaticGeometry(BinaryReader reader)
        {
            NiFile file = new NiFile();
            file.Header = new NiHeader(file, reader);
            if ((uint)file.Version != 0x14030009 || file.Header.UserVersion != 0 || file.Header.LittleEndian != 1)
                throw new NotSupportedException("Static LOS requires little-endian NIF 20.3.0.9, user version 0.");

            file.ObjectsByRef = new Dictionary<uint, NiObject>();
            for (uint index = 0; index < file.Header.NumBlocks; index++)
                file.ReadStaticBlock(reader, index);

            file.Footer = new NiFooter(file, reader);
            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Unexpected data after NIF footer.");
            file.FixStaticReferences();
            return file;
        }

        private void ReadStaticBlock(BinaryReader reader, uint index)
        {
            ushort typeIndex = Header.BlockTypeIndex[index];
            if (typeIndex >= Header.BlockTypes.Length)
                throw new InvalidDataException("NIF block type index out of range at block " + index + ".");
            string name = Header.BlockTypes[typeIndex].Value;
            uint size = Header.BlockSizes[index];
            long offset = reader.BaseStream.Position;
            if (size > int.MaxValue || size > reader.BaseStream.Length - offset)
                throw new InvalidDataException("NIF block " + index + " exceeds the file.");

            // A bounded stream prevents an incompatible parser consuming the next block.
            using (MemoryStream stream = new MemoryStream(reader.ReadBytes((int)size), false))
            using (BinaryReader block = new BinaryReader(stream))
            {
                try
                {
                    bool prefixOnly;
                    NiObject value = ReadStaticObject(name, block, out prefixOnly);
                    if (!prefixOnly && stream.Position != stream.Length)
                        throw new InvalidDataException("Static parser did not consume the declared block size.");
                    ObjectsByRef.Add(index, value);
                }
                catch (Exception ex)
                {
                    throw new InvalidDataException("NIF block " + index + " (" + name + ") at 0x"
                        + offset.ToString("X") + ", size " + size + ": " + ex.Message, ex);
                }
            }
        }

        private NiObject ReadStaticObject(string name, BinaryReader reader, out bool prefixOnly)
        {
            prefixOnly = false;
            switch (name)
            {
                case "NiNode": return new NiNode(this, reader);
                case "NiBillboardNode": return new NiBillboardNode(this, reader);
                case "NiSwitchNode": return new NiSwitchNode(this, reader);
                case "NiLODNode": return new NiLODNode(this, reader);
                case "NiRangeLODData": return new NiRangeLODData(this, reader);
                case "NiTriShape": return new NiTriShape(this, reader);
                case "NiTriShapeData": return new NiTriShapeData(this, reader);
                case "NiTriStrips": return new NiTriStrips(this, reader);
                case "NiTriStripsData": return new NiTriStripsData(this, reader);
                case "NiCollisionData": return new NiCollisionData(this, reader);
                case "NiSortAdjustNode":
                    // The suffix changes rendering order, not the child list/transform.
                    prefixOnly = true;
                    return new NiNode(this, reader);
                case "NiScreenLODData":
                    // Retain the existing first-child selection for screen-based LOD.
                    prefixOnly = true;
                    return new NiLODData(this, reader);
                case "NiParticleSystem":
                case "NiMeshParticleSystem":
                case "NiTextureEffect":
                case "NiDirectionalLight":
                case "NiPointLight":
                case "NiAmbientLight":
                    // Known non-triangle scene leaves still have a parent/transform.
                    prefixOnly = true;
                    return new NiAVObject(this, reader);
                default:
                    // An opaque block cannot satisfy a required geometry/scene link.
                    prefixOnly = true;
                    return new NiObject(this, reader);
            }
        }

        private void FixStaticReferences()
        {
            foreach (NiObject value in ObjectsByRef.Values)
            {
                NiNode node = value as NiNode;
                if (node != null)
                {
                    foreach (NiRef<NiAVObject> child in node.Children)
                    {
                        ResolveStaticReference(child, "scene child");
                        if (!child.IsValid())
                            continue;
                        if (child.Object.Parent != null)
                            throw new InvalidDataException("NIF scene child has multiple parents.");
                        child.Object.Parent = node;
                    }
                }

                NiLODNode lod = value as NiLODNode;
                if (lod != null)
                    ResolveStaticReference(lod.LODLevelData, "LOD data");
                NiTriBasedGeometry geometry = value as NiTriBasedGeometry;
                if (geometry != null)
                    ResolveStaticReference(geometry.Data, "triangle data");
                NiAVObject av = value as NiAVObject;
                if (av != null)
                    ResolveStaticReference(av.CollisionObject, "collision data");
            }

            // Validate every parent chain, including unreachable blocks, before walking.
            foreach (NiObject value in ObjectsByRef.Values)
            {
                NiAVObject current = value as NiAVObject;
                for (int depth = 0; current != null; depth++)
                {
                    if (depth >= ObjectsByRef.Count)
                        throw new InvalidDataException("Cycle in NIF scene parents.");
                    current = current.Parent;
                }
            }
            foreach (NiRef<NiObject> root in Footer.RootNodes)
            {
                ResolveStaticReference(root, "root");
                if (root.IsValid() && !(root.Object is NiAVObject))
                    throw new NotSupportedException("Unsupported NIF scene root at block " + root.RefId + ".");
            }
        }

        private void ResolveStaticReference<T>(NiRef<T> reference, string role) where T : NiObject
        {
            if (reference == null || !reference.IsValid())
                return;
            NiObject target;
            if (!ObjectsByRef.TryGetValue(reference.RefId, out target) || !(target is T))
                throw new InvalidDataException("Unsupported or invalid NIF " + role + " reference " + reference.RefId + ".");
            reference.SetRef(this);
        }
    }
}
