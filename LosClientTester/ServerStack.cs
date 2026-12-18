using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace LosClientTester
{
    /// <summary>
    /// A disposable copy of the server: its own MySQL (shared memory only, no TCP port) restored from
    /// the tracked dumps and migrations, and a copy of the Release build pointed at it and moved onto
    /// the test port block. The user's databases, configs and servers are never touched.
    /// </summary>
    public sealed class ServerStack
    {
        readonly TesterSettings _s;
        readonly PortBlock _ports;
        readonly string _work, _memoryName;
        readonly Action<string> _log;
        readonly CancellationToken _cancel;
        readonly Dictionary<string, Process> _services = new Dictionary<string, Process>();
        Process _mysqld;
        string _mysqlBin;

        public static readonly string[] ServiceOrder = { "AccountCacher", "LauncherServer", "LobbyServer", "WorldServer" };

        public string Release => Path.Combine(_work, "Release");
        public string Password { get; private set; }

        public ServerStack(TesterSettings settings, PortBlock ports, string work, string id, Action<string> log, CancellationToken cancel)
        {
            _s = settings; _ports = ports; _work = work; _memoryName = "WARLOS" + id; _log = log; _cancel = cancel;
        }

        string MySqlTool(string name) => Path.Combine(_mysqlBin, name);
        string ClientArgs => $"--no-defaults --protocol=MEMORY --shared-memory-base-name={_memoryName} --user=root --batch --skip-column-names";

        void Sql(string statement) => SystemProbe.RunAndRead(MySqlTool("mysql.exe"), $"{ClientArgs} \"--execute={statement}\"");

        void Import(string file, string schema)
        {
            _cancel.ThrowIfCancellationRequested();
            // "source" reads the file itself: nothing passes through redirected standard input.
            string path = file.Replace('\\', '/');
            SystemProbe.RunAndRead(MySqlTool("mysql.exe"), $"{ClientArgs} {schema} \"--execute=source {path}\"", 30 * 60 * 1000);
        }

        public void RestoreDatabase()
        {
            _mysqlBin = string.IsNullOrWhiteSpace(_s.MySqlBin) ? SystemProbe.FindMySqlBin() : _s.MySqlBin;
            if (!File.Exists(MySqlTool("mysqld.exe")) || !File.Exists(MySqlTool("mysql.exe")))
                throw new InvalidOperationException("mysqld.exe and mysql.exe are not in " + _mysqlBin);
            string db = Path.Combine(_s.RepositoryRoot, "Database");
            SystemProbe.RunAndRead(_s.SevenZip, $"e -y \"-o{_work}\" \"{Path.Combine(db, "war_world.7z")}\" war_world.sql", 10 * 60 * 1000);
            string data = Path.Combine(_work, "data");
            SystemProbe.RunAndRead(MySqlTool("mysqld.exe"), $"--no-defaults --initialize-insecure \"--datadir={data}\"", 5 * 60 * 1000);
            _mysqld = Process.Start(new ProcessStartInfo(MySqlTool("mysqld.exe"),
                $"--no-defaults \"--datadir={data}\" --skip-networking --mysqlx=OFF --shared-memory --shared-memory-base-name={_memoryName} --max-allowed-packet=256M")
            { UseShellExecute = false, CreateNoWindow = true });
            for (int i = 0; ; i++)
            {
                _cancel.ThrowIfCancellationRequested();
                if (_mysqld.HasExited) throw new InvalidOperationException("The test MySQL exited during startup.");
                try { Sql("SELECT 1"); break; }
                catch (InvalidOperationException) when (i < 60) { Thread.Sleep(1000); }
            }
            Sql("CREATE DATABASE war_accounts; CREATE DATABASE war_characters; CREATE DATABASE war_world;");
            Import(Path.Combine(db, "war_accounts.sql"), "war_accounts");
            Import(Path.Combine(db, "war_characters.sql"), "war_characters");
            Import(Path.Combine(_work, "war_world.sql"), "war_world");
            foreach (var migration in Directory.GetFiles(db, "*.sql").Where(f => Regex.IsMatch(Path.GetFileName(f), @"^\d{2}_.*\.sql$")).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                Import(migration, "war_world");
            File.Delete(Path.Combine(_work, "war_world.sql"));
            Password = Guid.NewGuid().ToString("N").Substring(0, 12);
            // A plaintext Password is converted to the canonical hash on first login (AccountMgr.CheckPendingPassword).
            Sql("INSERT INTO war_accounts.accounts (Username,Password,CryptPassword,Ip,Token,GmLevel,Banned,InvalidPasswordCount,noSurname) " +
                $"VALUES ('losaudit','{Password}','','127.0.0.1','',5,0,0,0)");
            Sql($"UPDATE war_accounts.realms SET Port={_ports.World}");
        }

        /// <summary>Edits values in place: no byte-order mark (the game's own parser rejects one) and whitespace kept.</summary>
        public static void SetXml(string path, IDictionary<string, string> values)
        {
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(path);
            foreach (var pair in values)
            {
                var nodes = doc.SelectNodes(pair.Key);
                if (nodes == null || nodes.Count == 0) throw new InvalidOperationException($"No {pair.Key} in {path}");
                foreach (XmlNode n in nodes)
                    if (n is XmlAttribute) n.Value = pair.Value; else n.InnerText = pair.Value;
            }
            using (var writer = XmlWriter.Create(path, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
                doc.Save(writer);
        }

        public void PrepareBuild()
        {
            // robocopy exit codes below 8 mean success.
            var copy = Process.Start(new ProcessStartInfo("robocopy.exe", $"\"{_s.BuildRoot}\" \"{Release}\" /E /XD logs /NFL /NDL /NJH /NJS /NP")
            { UseShellExecute = false, CreateNoWindow = true });
            copy.WaitForExit();
            if (copy.ExitCode >= 8) throw new InvalidOperationException("Copying the build failed (robocopy " + copy.ExitCode + ").");
            string c = Path.Combine(Release, "Configs");
            foreach (var name in new[] { "World.xml", "Account.xml" })
            {
                var doc = new XmlDocument { PreserveWhitespace = true };
                string path = Path.Combine(c, name);
                doc.Load(path);
                foreach (XmlNode node in doc.SelectNodes("//*[Username and Password and Custom]"))
                {
                    node["Port"].InnerText = "1";
                    node["Username"].InnerText = "root";
                    node["Password"].InnerText = "";
                    node["Custom"].InnerText += ";Protocol=SharedMemory;Shared Memory Name=" + _memoryName;
                }
                using (var writer = XmlWriter.Create(path, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
                    doc.Save(writer);
            }
            SetXml(Path.Combine(c, "Account.xml"), new Dictionary<string, string> { { "//RpcPort", _ports.Rpc + "" }, { "//RpcClientStartingPort", _ports.RpcClients + "" } });
            SetXml(Path.Combine(c, "Launcher.xml"), new Dictionary<string, string> { { "//LauncherServerPort", _ports.Launcher + "" }, { "//RpcServerPort", _ports.Rpc + "" } });
            SetXml(Path.Combine(c, "Lobby.xml"), new Dictionary<string, string> { { "//ClientPort", _ports.Lobby + "" }, { "//RpcServerPort", _ports.Rpc + "" } });
            SetXml(Path.Combine(c, "World.xml"), new Dictionary<string, string> {
                { "//RpcServerPort", _ports.Rpc + "" }, { "//APIPort", _ports.Api + "" }, { "//BotEditorAPIPort", _ports.BotEditorApi + "" } });
            foreach (var login in new[] { Path.Combine(c, "mythloginserviceconfig.xml"), Path.Combine(Release, "Launcher", "mythloginserviceconfig.xml") })
                SetXml(login, new Dictionary<string, string> { { "//Port[text()='8048']", _ports.Lobby + "" } });
            // PatchMYP: the client reads the lobby address from mythloginserviceconfig.xml inside data.myp;
            // unless the launcher writes ours there it keeps the stored 8048, the standard lobby.
            SetXml(Path.Combine(Release, "Launcher", "Launcher.exe.config"), new Dictionary<string, string> {
                { "//appSettings/add[@key='LauncherServerPort']/@value", _ports.Launcher + "" },
                { "//appSettings/add[@key='ServerPatchPort']/@value", _ports.Patch + "" },
                { "//appSettings/add[@key='PatchMYP']/@value", "true" } });
        }

        Process StartService(string name)
        {
            var p = Process.Start(new ProcessStartInfo(Path.Combine(Release, name + ".exe"))
            {
                WorkingDirectory = Release, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                // Game listeners bind 127.0.0.1 instead of every interface (FrameWork TCPManager.InitSocket).
                // Only a network-facing listener makes Windows Firewall ask, and each run's work folder is
                // a new path it would ask about again, so loopback-only keeps every run prompt-free.
                EnvironmentVariables = { ["PROJECTWAR_LOOPBACK_ONLY"] = "1" }
            });
            _services[name] = p;
            _log($"{name} started (PID {p.Id})");
            return p;
        }

        void WaitPort(int port, Process p, int seconds)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < deadline)
            {
                _cancel.ThrowIfCancellationRequested();
                if (p.HasExited) throw new InvalidOperationException($"{p.ProcessName} exited during startup. See {Path.Combine(Release, "logs")}.");
                using (var client = new TcpClient())
                {
                    try { client.Connect("127.0.0.1", port); return; }
                    catch (SocketException) { Thread.Sleep(500); }
                }
            }
            throw new TimeoutException($"Port {port} did not open within {seconds} seconds.");
        }

        public void StartServices()
        {
            WaitPort(_ports.Rpc, StartService("AccountCacher"), 60);
            WaitPort(_ports.Launcher, StartService("LauncherServer"), 60);
            WaitPort(_ports.Lobby, StartService("LobbyServer"), 60);
            var world = StartService("WorldServer");
            var deadline = DateTime.UtcNow.AddMinutes(5);
            EventWaitHandle ready;
            while (!EventWaitHandle.TryOpenExisting("Local\\ProjectWAR.WorldReady." + world.Id, out ready))
            {
                _cancel.ThrowIfCancellationRequested();
                if (world.HasExited) throw new InvalidOperationException("WorldServer exited during startup. See " + Path.Combine(Release, "logs") + ".");
                if (DateTime.UtcNow >= deadline) throw new TimeoutException("WorldServer was not ready within five minutes.");
                Thread.Sleep(500);
            }
            ready.Dispose();
            WaitPort(_ports.World, world, 60);
        }

        /// <summary>
        /// Stops each service through its console's exit command (WorldServer saves and shuts down as on
        /// Ctrl+C), killing it only after 90 seconds, then stops MySQL. Each step is independent.
        /// </summary>
        public void Stop()
        {
            foreach (var name in ServiceOrder.Reverse())
            {
                Process p;
                if (!_services.TryGetValue(name, out p)) continue;
                try
                {
                    if (p.HasExited) continue;
                    try
                    {
                        var bytes = Encoding.ASCII.GetBytes(".exit\r\n");
                        p.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                        p.StandardInput.BaseStream.Flush();
                        p.StandardInput.Close();
                    }
                    catch (IOException) { }
                    if (!p.WaitForExit(90000))
                    {
                        _log($"{name} did not stop within 90 seconds; terminating it.");
                        SystemProbe.TryKill(p);
                    }
                    _log($"{name} stopped");
                }
                catch (Exception e) { _log($"Stopping {name} failed: {e.Message}"); }
            }
            if (_mysqld != null && !_mysqld.HasExited)
            {
                try
                {
                    try { SystemProbe.RunAndRead(MySqlTool("mysqladmin.exe"), $"--no-defaults --protocol=MEMORY --shared-memory-base-name={_memoryName} --user=root shutdown"); }
                    catch (Exception e) { _log("mysqladmin shutdown failed: " + e.Message); }
                    if (!_mysqld.WaitForExit(30000)) SystemProbe.TryKill(_mysqld);
                    _log("Test MySQL stopped");
                }
                catch (Exception e) { _log("Stopping MySQL failed: " + e.Message); }
            }
        }
    }
}
