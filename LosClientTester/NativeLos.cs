using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace LosClientTester
{
    /// <summary>
    /// Replays LOS reports through WarZone64.dll exactly as WorldServer asks them (Unit.LOSHit: both
    /// ends 72 units up, terrain and normal test on, 190 triangles). The DLL holds one LOS folder per
    /// process, so each folder is scored by a child copy of this program (--score-child).
    /// </summary>
    public static class NativeLos
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Hit
        {
            public int Result;
            public float X, Y, Z, SafeX, SafeY, SafeZ;
            public int Fixture, Surface;
            public float Depth;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibrary(string path);

        [DllImport("WarZone64.dll", CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
        static extern void InitZones(string path, int triCount);

        [DllImport("WarZone64.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void LoadZone(int zone);

        [DllImport("WarZone64.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern void UnLoadZone(int zone);

        [DllImport("WarZone64.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int SegmentIntersect(int zoneA, int zoneB, float ox, float oy, float oz, float tx, float ty, float tz,
            [MarshalAs(UnmanagedType.I1)] bool terrain, [MarshalAs(UnmanagedType.I1)] bool normalTest, int triCount, ref Hit hit);

        /// <summary>Zone origin (chunk 7 of an OCC v3 file): the offsets that turn zone-local into world units.</summary>
        static bool ZoneOrigin(string path, out int ox, out int oy)
        {
            ox = oy = 0;
            var data = File.ReadAllBytes(path);
            if (data.Length <= 32 || data[0] != 'O' || data[1] != 'C' || data[2] != 'C' || data[3] != 3 || data[4] != 0x10) return false;
            int pos = 16;
            while (pos + 8 <= data.Length)
            {
                int kind = BitConverter.ToInt32(data, pos), size = BitConverter.ToInt32(data, pos + 4);
                pos += 8;
                if (size < 0 || pos + size > data.Length) return false;
                if (kind == 7 && size == 28)
                {
                    ox = BitConverter.ToInt32(data, pos + 12);
                    oy = BitConverter.ToInt32(data, pos + 16);
                    return true;
                }
                pos += size;
            }
            return false;
        }

        /// <summary>Child-process entry: answer every report in reportsFile against losRoot, write "key\t1|0" lines.</summary>
        public static int ScoreChild(string dll, string losRoot, string reportsFile, string output)
        {
            if (LoadLibrary(Path.GetFullPath(dll)) == IntPtr.Zero)
                throw new InvalidOperationException("Cannot load " + dll + " (error " + Marshal.GetLastWin32Error() + ").");
            InitZones(Path.GetFullPath(losRoot), 190);
            var reports = File.ReadAllLines(reportsFile).Where(l => l.Length > 0).Select(LosReport.Parse).ToList();
            var answers = new StringBuilder();
            foreach (int zone in reports.Select(r => r.Zone).Distinct().OrderBy(z => z))
            {
                string bin = Path.Combine(losRoot, zone + ".bin");
                int ox, oy;
                if (!File.Exists(bin) || !ZoneOrigin(bin, out ox, out oy)) continue;
                LoadZone(zone);
                foreach (var r in reports.Where(r => r.Zone == zone))
                {
                    var hit = new Hit();
                    SegmentIntersect(zone, zone, ox + r.Px, oy + r.Py, r.Pz + 72f, ox + r.Tx, oy + r.Ty, r.Tz + 72f, true, true, 190, ref hit);
                    answers.Append(r.Key).Append('\t').Append(hit.Result == 0 ? '1' : '0').Append('\n');
                }
                UnLoadZone(zone);
            }
            File.WriteAllText(output, answers.ToString());
            return 0;
        }
    }
}
