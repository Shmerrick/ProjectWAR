using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LosClientTester
{
    /// <summary>One TCP endpoint pair and the process that owns it.</summary>
    public struct TcpEntry
    {
        public int Pid;
        public int LocalPort;
        public int RemotePort;
        public bool Listening;
        public bool RemoteIsLoopback;
        public bool LocalIsLoopback;
        public string State;
    }

    /// <summary>Read-only questions about this machine, answered without PowerShell.</summary>
    public static class SystemProbe
    {
        const int AF_INET = 2, AF_INET6 = 23, TCP_TABLE_OWNER_PID_ALL = 5, MIB_TCP_STATE_LISTEN = 2;

        [DllImport("iphlpapi.dll", SetLastError = true)]
        static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, uint reserved);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        struct MemoryStatus
        {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        static readonly string[] States = { "", "Closed", "Listen", "SynSent", "SynReceived", "Established", "FinWait1", "FinWait2", "CloseWait", "Closing", "LastAck", "TimeWait", "DeleteTcb" };

        /// <summary>Every IPv4 and IPv6 TCP endpoint on the machine, with its owning process.</summary>
        public static List<TcpEntry> TcpTable()
        {
            var list = new List<TcpEntry>();
            ReadTable(AF_INET, list);
            ReadTable(AF_INET6, list);
            return list;
        }

        static void ReadTable(int family, List<TcpEntry> list)
        {
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, TCP_TABLE_OWNER_PID_ALL, 0);
            for (int attempt = 0; attempt < 4; attempt++)
            {
                size += 4096;
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try
                {
                    int used = size;
                    uint result = GetExtendedTcpTable(buffer, ref used, false, family, TCP_TABLE_OWNER_PID_ALL, 0);
                    if (result == 122) { size = used; continue; } // ERROR_INSUFFICIENT_BUFFER: the table grew.
                    if (result != 0) throw new InvalidOperationException("GetExtendedTcpTable failed: " + result);
                    int count = Marshal.ReadInt32(buffer);
                    int rowSize = family == AF_INET ? 24 : 56;
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr row = buffer + 4 + i * rowSize;
                        var e = new TcpEntry();
                        int state;
                        if (family == AF_INET)
                        {
                            state = Marshal.ReadInt32(row, 0);
                            e.LocalIsLoopback = ((uint)Marshal.ReadInt32(row, 4) & 0xFF) == 127;
                            e.LocalPort = Port(Marshal.ReadInt32(row, 8));
                            uint remote = (uint)Marshal.ReadInt32(row, 12);
                            e.RemotePort = Port(Marshal.ReadInt32(row, 16));
                            e.Pid = Marshal.ReadInt32(row, 20);
                            e.RemoteIsLoopback = (remote & 0xFF) == 127;
                        }
                        else
                        {
                            var local = new byte[16];
                            Marshal.Copy(row, local, 0, 16);
                            e.LocalIsLoopback = IsIpv6Loopback(local);
                            e.LocalPort = Port(Marshal.ReadInt32(row, 20));
                            var remote = new byte[16];
                            Marshal.Copy(row + 24, remote, 0, 16);
                            e.RemotePort = Port(Marshal.ReadInt32(row, 44));
                            state = Marshal.ReadInt32(row, 48);
                            e.Pid = Marshal.ReadInt32(row, 52);
                            e.RemoteIsLoopback = IsIpv6Loopback(remote);
                        }
                        e.Listening = state == MIB_TCP_STATE_LISTEN;
                        e.State = state > 0 && state < States.Length ? States[state] : state.ToString();
                        list.Add(e);
                    }
                    return;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            throw new InvalidOperationException("The TCP table kept changing size.");
        }

        static int Port(int raw) => ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);

        static bool IsIpv6Loopback(byte[] a)
        {
            for (int i = 0; i < 15; i++) if (a[i] != 0) return false;
            return a[15] == 1;
        }

        /// <summary>Full image path of a process, or null when it cannot be read.</summary>
        public static string ProcessPath(int pid)
        {
            IntPtr handle = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (handle == IntPtr.Zero) return null;
            try
            {
                var name = new StringBuilder(1024);
                int size = name.Capacity;
                return QueryFullProcessImageName(handle, 0, name, ref size) ? name.ToString(0, size) : null;
            }
            finally { CloseHandle(handle); }
        }

        public static bool IsUnder(string path, string root) =>
            path != null && path.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

        /// <summary>Free commit (RAM plus page file) in GB.</summary>
        public static double FreeCommitGb()
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            if (!GlobalMemoryStatusEx(ref status)) throw new InvalidOperationException("GlobalMemoryStatusEx failed.");
            return status.AvailPageFile / (1024.0 * 1024 * 1024);
        }

        /// <summary>Port ranges Windows reserves (netsh int ipv4 show excludedportrange).</summary>
        public static List<int[]> ExcludedPortRanges()
        {
            var ranges = new List<int[]>();
            string output = RunAndRead(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "int ipv4 show excludedportrange protocol=tcp");
            foreach (Match m in Regex.Matches(output, @"^\s*(\d+)\s+(\d+)", RegexOptions.Multiline))
                ranges.Add(new[] { int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value) });
            return ranges;
        }

        /// <summary>
        /// Processes a crashed earlier run left behind: anything running from a ProjectWAR-losaudit-*
        /// work folder, and any mysqld whose data directory is one. Nothing else is ever matched.
        /// </summary>
        public static List<Process> OrphansOfEarlierRuns()
        {
            var found = new List<Process>();
            string workPrefix = Path.Combine(Path.GetTempPath(), "ProjectWAR-losaudit-");
            using (var searcher = new ManagementObjectSearcher("SELECT ProcessId, Name, ExecutablePath, CommandLine FROM Win32_Process"))
            using (var results = searcher.Get())
            {
                foreach (ManagementObject p in results)
                {
                    using (p)
                    {
                        string exe = p["ExecutablePath"] as string;
                        string name = p["Name"] as string;
                        string command = p["CommandLine"] as string;
                        bool mine = (exe != null && exe.StartsWith(workPrefix, StringComparison.OrdinalIgnoreCase)) ||
                                    (string.Equals(name, "mysqld.exe", StringComparison.OrdinalIgnoreCase) &&
                                     command != null && command.IndexOf("ProjectWAR-losaudit-", StringComparison.OrdinalIgnoreCase) >= 0);
                        if (!mine) continue;
                        try { found.Add(Process.GetProcessById(Convert.ToInt32(p["ProcessId"]))); }
                        catch (ArgumentException) { } // Already gone.
                    }
                }
            }
            return found;
        }

        /// <summary>The bin folder of the one running MySQL service, else a standard install.</summary>
        public static string FindMySqlBin()
        {
            var bins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var service in ServiceController.GetServices())
            {
                using (service)
                {
                    if (!service.ServiceName.StartsWith("MySQL", StringComparison.OrdinalIgnoreCase) ||
                        service.Status != ServiceControllerStatus.Running) continue;
                    using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + service.ServiceName))
                    {
                        var image = key?.GetValue("ImagePath") as string;
                        if (image == null) continue;
                        var m = Regex.Match(image, @"^\s*(?:""([^""]+\\mysqld\.exe)""|(.+?\\mysqld\.exe))(?:\s|$)", RegexOptions.IgnoreCase);
                        if (m.Success)
                            bins.Add(Path.GetDirectoryName(Environment.ExpandEnvironmentVariables(m.Groups[1].Value + m.Groups[2].Value)));
                    }
                }
            }
            if (bins.Count == 1) foreach (var b in bins) return b;
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach (var version in new[] { "8.4", "8.0" })
            {
                string candidate = Path.Combine(programFiles, "MySQL", "MySQL Server " + version, "bin");
                if (File.Exists(Path.Combine(candidate, "mysqld.exe"))) return candidate;
            }
            throw new InvalidOperationException("Could not locate MySQL Server. Set MySqlBin.");
        }

        /// <summary>Runs a console program without a window and returns stdout; throws on a non-zero exit.</summary>
        public static string RunAndRead(string file, string arguments, int timeoutMs = 60000)
        {
            var info = new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var p = Process.Start(info))
            {
                var error = p.StandardError.ReadToEndAsync();
                string output = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(timeoutMs)) { TryKill(p); throw new System.TimeoutException(Path.GetFileName(file) + " did not finish."); }
                if (p.ExitCode != 0)
                    throw new InvalidOperationException(Path.GetFileName(file) + " failed (" + p.ExitCode + "): " + Tail(error.Result + output, 400));
                return output;
            }
        }

        public static string Tail(string text, int length) =>
            text == null ? "" : (text.Length <= length ? text : text.Substring(text.Length - length)).Trim();

        public static void TryKill(Process p)
        {
            try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
