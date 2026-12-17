using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace LosClientTester
{
    /// <summary>
    /// The tester's own port block, and a watchdog that holds the run to it. Every process started
    /// from the work folder or the test client folder may listen only on a block port, and may hold
    /// a loopback connection only when one of its two ends is a block port (the accepted side of a
    /// block listener sees the caller's ephemeral port as its remote end). Anything else (8000, the
    /// standard 8048, a server the user already runs) closes the client and fails the run, and so does
    /// listening on anything but loopback, which would stop an unattended run at a firewall prompt.
    /// </summary>
    public sealed class PortBlock
    {
        public int RpcClients, Rpc, World, Launcher, Lobby, Patch, Api, BotEditorApi;

        public PortBlock(int b)
        {
            RpcClients = b; Rpc = b + 800; World = b + 1300; Launcher = b + 2000;
            Lobby = b + 2048; Patch = b + 2080; Api = b + 3932; BotEditorApi = b + 3933;
        }

        public IEnumerable<KeyValuePair<string, int>> Named()
        {
            for (int i = 0; i <= 10; i++) yield return new KeyValuePair<string, int>("RPC client", RpcClients + i);
            yield return new KeyValuePair<string, int>("RPC", Rpc);
            yield return new KeyValuePair<string, int>("world", World);
            yield return new KeyValuePair<string, int>("launcher", Launcher);
            yield return new KeyValuePair<string, int>("lobby", Lobby);
            yield return new KeyValuePair<string, int>("patch", Patch);
            yield return new KeyValuePair<string, int>("API", Api);
            yield return new KeyValuePair<string, int>("bot editor API", BotEditorApi);
        }

        public HashSet<int> All() => new HashSet<int>(Named().Select(p => p.Value));

        /// <summary>Throws unless every block port is free and not reserved by Windows.</summary>
        public void RequireFree()
        {
            var listening = new HashSet<int>(SystemProbe.TcpTable().Where(e => e.Listening).Select(e => e.LocalPort));
            var excluded = SystemProbe.ExcludedPortRanges();
            foreach (var p in Named())
            {
                if (listening.Contains(p.Value))
                    throw new InvalidOperationException($"Test port {p.Value} ({p.Key}) is already in use. Choose another PortBase.");
                foreach (var r in excluded)
                    if (p.Value >= r[0] && p.Value <= r[1])
                        throw new InvalidOperationException($"Test port {p.Value} ({p.Key}) is reserved by Windows ({r[0]}-{r[1]}). Choose another PortBase.");
            }
        }
    }

    public sealed class PortGuard : IDisposable
    {
        readonly HashSet<int> _allowed;
        readonly string[] _roots;
        readonly Thread _thread;
        volatile bool _stop;

        /// <summary>Set once, to the first violation seen; null while the run is clean.</summary>
        public string Violation { get; private set; }

        public PortGuard(PortBlock block, params string[] roots)
        {
            _allowed = block.All();
            _roots = roots;
            _thread = new Thread(Watch) { IsBackground = true, Name = "Port guard" };
            _thread.Start();
        }

        void Watch()
        {
            var names = new Dictionary<int, string>();
            while (!_stop)
            {
                try
                {
                    foreach (var e in SystemProbe.TcpTable())
                    {
                        int port = 0;
                        string why = "outside the test block";
                        if (e.Listening)
                        {
                            if (!_allowed.Contains(e.LocalPort)) port = e.LocalPort;
                            // Listening beyond loopback is what makes Windows Firewall ask for permission.
                            else if (!e.LocalIsLoopback) { port = e.LocalPort; why = "on a network address, not loopback only (Windows Firewall would prompt)"; }
                        }
                        else if (e.RemoteIsLoopback && e.RemotePort != 0 && !_allowed.Contains(e.LocalPort) && !_allowed.Contains(e.RemotePort))
                            port = e.RemotePort;
                        if (port == 0) continue;
                        string path;
                        if (!names.TryGetValue(e.Pid, out path)) names[e.Pid] = path = SystemProbe.ProcessPath(e.Pid);
                        if (!_roots.Any(r => SystemProbe.IsUnder(path, r))) continue;
                        Violation = $"{Path.GetFileName(path)} (PID {e.Pid}) used port {port} ({e.State}), {why}.";
                        foreach (var war in Process.GetProcessesByName("WAR"))
                            using (war) if (_roots.Any(r => SystemProbe.IsUnder(SystemProbe.ProcessPath(war.Id), r))) SystemProbe.TryKill(war);
                        return;
                    }
                }
                catch (InvalidOperationException) { } // The table read failed once; try again next pass.
                if (names.Count > 4096) names.Clear();
                Thread.Sleep(500);
            }
        }

        public void Dispose()
        {
            _stop = true;
            _thread.Join(2000);
        }
    }
}
