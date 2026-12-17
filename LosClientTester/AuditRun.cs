using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace LosClientTester
{
    /// <summary>
    /// One unattended in-client line-of-sight test. Nothing here needs an operator, only an unlocked
    /// desktop the game window can own while it runs.
    ///
    /// 1. Refuses to start if a test port is taken or reserved, memory is short, or WAR is running, and
    ///    stops anything a crashed earlier run left behind (only processes from its own work folders).
    /// 2. Restores a disposable MySQL from the tracked dumps and migrations and adds a GM test account.
    /// 3. Copies the Release build onto the test port block and starts the four services in order.
    /// 4. Logs the 1.4.8 client in through the launcher and drives it by reading the screen: creates a
    ///    Destruction character, turns on .losaudit, teleports to each spot and cycles Tab targets.
    ///    For every target the client reports its own LOS verdict, and WorldServer logs it beside the
    ///    server's LOSHit answer (WorldServer/Managers/LosAudit.cs).
    /// 5. Closes everything (services through their exit command) and scores the log: client against
    ///    server, then a replay of every report on the prebuilt and generated LOS sets.
    ///
    /// It fails if too few reports arrive, if the replay cannot reproduce the server's own answers, if
    /// the generated set agrees with the client less often than the prebuilt set, or if any test
    /// process touched a port outside the block.
    /// </summary>
    public sealed class AuditRun
    {
        readonly TesterSettings _s;
        readonly Action<string> _log;
        readonly CancellationToken _cancel;
        readonly bool _withClient;

        public string ReportDir { get; private set; }
        public Action OnClientStarting, OnClientFinished;

        public AuditRun(TesterSettings resolved, bool withClient, Action<string> log, CancellationToken cancel)
        {
            _s = resolved; _withClient = withClient; _cancel = cancel;
            _log = text => log($"[{DateTime.Now:HH:mm:ss}] {text}");
        }

        /// <summary>Runs the test; returns the verdict line. Throws with the reason on failure.</summary>
        public string Execute()
        {
            var ports = new PortBlock(_s.PortBase);
            foreach (var orphan in SystemProbe.OrphansOfEarlierRuns())
                using (orphan)
                {
                    _log($"Stopping {orphan.ProcessName} (PID {orphan.Id}) left by an earlier test run.");
                    SystemProbe.TryKill(orphan);
                }
            double free = SystemProbe.FreeCommitGb();
            if (free < _s.MinFreeMemoryGb)
                throw new InvalidOperationException($"Only {free:0.0} GB of memory is free; the test needs {_s.MinFreeMemoryGb} GB. Close something large and retry.");
            if (_withClient && Process.GetProcessesByName("WAR").Length > 0)
                throw new InvalidOperationException("Close the running WAR client first; the test drives the only client window.");
            ports.RequireFree();

            string id = Guid.NewGuid().ToString("N");
            string work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ProjectWAR-losaudit-" + id)).FullName;
            ReportDir = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ProjectWAR", "LosClientAudits", id)).FullName;
            _log($"Report folder {ReportDir}");
            _log($"Test ports {ports.RpcClients}-{ports.BotEditorApi} (lobby {ports.Lobby}, world {ports.World}); nothing else may be used.");

            var stack = new ServerStack(_s, ports, work, id, _log, _cancel);
            PortGuard guard = null;
            bool keepWork = _s.KeepWork;
            try
            {
                if (_withClient) PrepareClient();
                _log("Restoring a disposable database");
                stack.RestoreDatabase();
                _log("Database ready");
                stack.PrepareBuild();
                guard = new PortGuard(ports, work, _s.ClientRoot);
                stack.StartServices();
                _log("All four services ready");
                if (!_withClient)
                {
                    _log("Stack check complete: database, services and ports are good. The client was not started.");
                    return "PASS: server stack check";
                }
                RunClient(stack, ports);
            }
            catch
            {
                keepWork = true; // Keep the evidence of a failure.
                throw;
            }
            finally
            {
                Cleanup("stop the port guard", () => guard?.Dispose());
                Cleanup("close the client", () =>
                {
                    foreach (var war in Process.GetProcessesByName("WAR"))
                        using (war)
                            if (SystemProbe.IsUnder(SystemProbe.ProcessPath(war.Id), _s.ClientRoot))
                            {
                                if (!war.CloseMainWindow() || !war.WaitForExit(20000)) SystemProbe.TryKill(war);
                            }
                });
                Cleanup("stop the launcher", () =>
                {
                    foreach (var launcher in Process.GetProcessesByName("Launcher"))
                        using (launcher)
                            if (SystemProbe.IsUnder(SystemProbe.ProcessPath(launcher.Id), work)) SystemProbe.TryKill(launcher);
                });
                Cleanup("stop the services and database", stack.Stop);
                Cleanup("copy the server logs", () =>
                {
                    string logs = Path.Combine(stack.Release, "logs");
                    if (Directory.Exists(logs)) CopyDirectory(logs, Path.Combine(ReportDir, "server-logs"));
                });
                if (guard?.Violation != null)
                {
                    _log("PORT GUARD: " + guard.Violation);
                    File.WriteAllText(Path.Combine(ReportDir, "port-violation.txt"), guard.Violation);
                }
                OnClientFinished?.Invoke();
                if (!keepWork) Cleanup("remove the work folder", () => Directory.Delete(work, true));
                else _log("Work folder kept: " + work);
            }
            if (guard?.Violation != null) throw new InvalidOperationException("Port guard: " + guard.Violation);
            return Score();
        }

        void Cleanup(string what, Action step)
        {
            try { step(); }
            catch (Exception e) { _log($"Cleanup: {what} failed: {e.Message}"); }
        }

        static void CopyDirectory(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(to, file.Substring(from.Length).TrimStart('\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var output = File.Create(target)) input.CopyTo(output);
            }
        }

        /// <summary>A private copy of the client, sized to fit the screen and drawn without DPI stretching.</summary>
        void PrepareClient()
        {
            string war = Path.Combine(_s.ClientRoot, "WAR.exe");
            if (!File.Exists(war))
            {
                _log($"Copying the client from {_s.ClientSource} to {_s.ClientRoot} (one time, about 11 GB)");
                var copy = Process.Start(new ProcessStartInfo("robocopy.exe", $"\"{_s.ClientSource}\" \"{_s.ClientRoot}\" /E /NFL /NDL /NJH /NJS /NP")
                { UseShellExecute = false, CreateNoWindow = true });
                while (!copy.WaitForExit(1000)) _cancel.ThrowIfCancellationRequested();
                if (copy.ExitCode >= 8) throw new InvalidOperationException("Copying the client failed (robocopy " + copy.ExitCode + ").");
            }
            // WAR.exe is not DPI-aware, so on a scaled display Windows stretches its window: at 175% a
            // 1920x820 window grew to ~1435 physical pixels, ran into the taskbar and blurred the text the
            // OCR reads. Only this copy is marked DPI-aware (the flag is keyed by its path).
            using (var layers = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers"))
                layers.SetValue(war, "~ HIGHDPIAWARE");
            string settings = Path.Combine(_s.ClientRoot, "user", "UserSettings.xml");
            if (File.Exists(settings))
                ServerStack.SetXml(settings, new Dictionary<string, string> {
                    { "//Windowed/@width", _s.ClientWidth + "" }, { "//Windowed/@height", _s.ClientHeight + "" } });
        }

        void RunClient(ServerStack stack, PortBlock ports)
        {
            var steps = AuditPlan.Build(AuditPlan.LoadSpots(_s.SpotsFile), _s.TurnsPerSpot);
            _log($"Starting the client: {steps.Count} steps. The game window now owns the desktop; press Ctrl+Shift+F12 to stop.");
            OnClientStarting?.Invoke();
            string launcherPath = Path.Combine(stack.Release, "Launcher", "Launcher.exe");
            var info = new ProcessStartInfo(launcherPath, "--local-playtest-login")
            {
                WorkingDirectory = Path.GetDirectoryName(launcherPath), UseShellExecute = false, RedirectStandardInput = true
            };
            info.EnvironmentVariables["PROJECTWAR_CLIENT_ROOT"] = _s.ClientRoot;
            using (var launcher = Process.Start(info))
            {
                _log($"Launcher started (PID {launcher.Id}); signing in as losaudit");
                using (var writer = new BinaryWriter(launcher.StandardInput.BaseStream))
                {
                    writer.Write("losaudit");
                    writer.Write(stack.Password);
                }
            }
            string warPath = Path.Combine(_s.ClientRoot, "WAR.exe");
            Process game = null;
            var deadline = DateTime.UtcNow.AddMinutes(5);
            while (game == null)
            {
                _cancel.ThrowIfCancellationRequested();
                if (DateTime.UtcNow >= deadline) throw new TimeoutException("The client did not start within five minutes. See the launcher log in the work folder.");
                foreach (var p in Process.GetProcessesByName("WAR"))
                    if (game == null && string.Equals(SystemProbe.ProcessPath(p.Id), warPath, StringComparison.OrdinalIgnoreCase)) game = p;
                    else p.Dispose();
                if (game == null) Thread.Sleep(300);
            }
            using (game)
            {
                _log($"Client started (PID {game.Id})");
                deadline = DateTime.UtcNow.AddMinutes(1);
                while (true)
                {
                    _cancel.ThrowIfCancellationRequested();
                    game.Refresh();
                    if (game.HasExited) throw new InvalidOperationException("WAR exited before opening its main window.");
                    if (game.MainWindowHandle != IntPtr.Zero && game.MainWindowTitle.StartsWith("Warhammer: Age", StringComparison.Ordinal)) break;
                    if (DateTime.UtcNow >= deadline) throw new TimeoutException("Timed out waiting for the WAR window after the splash screen.");
                    Thread.Sleep(200);
                }
                GameWindow.Activate(game);
                Thread.Sleep(300);
                try { GameWindow.MoveToWorkAreaOrigin(game); }
                catch (InvalidOperationException e) { _log("Could not move the game window: " + e.Message); }
                new VisionDriver(game, ReportDir, _s.StepTimeoutSeconds, _log, _cancel).Run(steps);
                _log("Every step completed");
            }
        }

        string Score()
        {
            _log("Scoring");
            var logs = Directory.Exists(Path.Combine(ReportDir, "server-logs"))
                ? Directory.GetFiles(Path.Combine(ReportDir, "server-logs"), "LOS_AUDIT_*.log", SearchOption.AllDirectories) : new string[0];
            if (logs.Length == 0) throw new InvalidOperationException("No LOS audit log was written.");
            int targets;
            var server = LosScorer.ReadLogs(logs, out targets);
            string prebuilt = Path.Combine(_s.RepositoryRoot, "deps", "los");
            string generated = Path.Combine(_s.RepositoryRoot, "deps", "los-generated");
            bool haveGenerated = File.Exists(Path.Combine(generated, "1.bin"));
            var roots = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("prebuilt", prebuilt) };
            if (haveGenerated) roots.Add(new KeyValuePair<string, string>("generated", generated));
            string serverLabel = haveGenerated ? "generated" : "prebuilt";
            var result = LosScorer.Score(server, targets, FindWarZoneDll(), roots, serverLabel, Path.Combine(ReportDir, "score"));
            File.WriteAllText(Path.Combine(ReportDir, "summary.json"), LosScorer.ToJson(result));
            string description = LosScorer.Describe(result);
            File.WriteAllText(Path.Combine(ReportDir, "summary.txt"), description);
            foreach (var line in description.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries)) _log(line);

            if (result.Reports < _s.MinReports)
                throw new InvalidOperationException($"Only {result.Reports} client LOS reports arrived; at least {_s.MinReports} are needed.");
            if (result.ReplayMatchesServer < result.Scored[serverLabel])
                throw new InvalidOperationException("The replay did not reproduce the server's own answers, so the comparison cannot be trusted.");
            if (haveGenerated && result.Agrees["generated"] < result.Agrees["prebuilt"])
                throw new InvalidOperationException("The generated LOS set agrees with the client less often than the prebuilt set.");
            return $"PASS: {result.Reports} live client LOS reports";
        }

        string FindWarZoneDll()
        {
            foreach (var candidate in new[] {
                Path.Combine(_s.BuildRoot, "WarZone64.dll"), Path.Combine(_s.BuildRoot, "libs", "WarZone64.dll"),
                Path.Combine(_s.RepositoryRoot, "WorldServer", "WarZone64.dll") })
                if (File.Exists(candidate)) return candidate;
            throw new FileNotFoundException("WarZone64.dll not found in the build or WorldServer folder.");
        }
    }
}
