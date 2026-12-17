using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LosClientTester
{
    /// <summary>One client LOS verdict: where both stood (zone-local) and what the client said (96 seen, 32 hidden).</summary>
    public sealed class LosReport
    {
        public int Zone, Px, Py, Pz, Tx, Ty, Tz, Client;

        public bool ClientSees => Client == 96;
        public string Key => string.Join(",", Zone, Px, Py, Pz, Tx, Ty, Tz, Client);

        public static LosReport Parse(string key)
        {
            var v = key.Split(',', '\t', ' ').Where(s => s.Length > 0).Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            if (v.Length < 8) throw new FormatException("A report needs eight numbers: " + key);
            return new LosReport { Zone = v[0], Px = v[1], Py = v[2], Pz = v[3], Tx = v[4], Ty = v[5], Tz = v[6], Client = v[7] };
        }
    }

    /// <summary>
    /// Scores WorldServer's LOS audit log (WorldServer/Managers/LosAudit.cs writes one line per client
    /// verdict, beside the server's LOSHit answer). It counts how often server and client agree, then
    /// replays every report against each LOS set so the sets are compared on the same live verdicts.
    /// The set the server ran on must reproduce its logged answers: that checks the replay itself.
    /// </summary>
    public static class LosScorer
    {
        static readonly Regex Line = new Regex(@"zone=(\d+)\|player=(\d+),(\d+),(\d+)\|target=(\d+):(\d+):(\d+),(\d+),(\d+)\|client=(\d+)\|server=([01])\|name=(.*)$");

        public sealed class Result
        {
            public int Reports, ClientHidden, Targets, ServerAgrees;
            public List<int> Zones = new List<int>();
            public Dictionary<string, int> Agrees = new Dictionary<string, int>(), Scored = new Dictionary<string, int>();
            public int? ReplayMatchesServer;
            public string ServerLabel;
            public int SetsDisagree;
            public Dictionary<string, int> ClientSidesWith = new Dictionary<string, int>();
            public List<Dictionary<string, object>> Disagreements = new List<Dictionary<string, object>>();
        }

        /// <summary>Reads audit logs: first server answer per distinct report, plus distinct target names.</summary>
        public static Dictionary<string, bool> ReadLogs(IEnumerable<string> logs, out int targets)
        {
            var server = new Dictionary<string, bool>();
            var names = new HashSet<string>();
            foreach (var log in logs)
                foreach (var line in File.ReadLines(log))
                {
                    var m = Line.Match(line);
                    if (!m.Success) continue;
                    var g = m.Groups;
                    string key = string.Join(",", g[1].Value, g[2].Value, g[3].Value, g[4].Value, g[7].Value, g[8].Value, g[9].Value, g[10].Value);
                    if (!server.ContainsKey(key)) server[key] = g[11].Value == "1";
                    names.Add(g[12].Value);
                }
            targets = names.Count;
            return server;
        }

        /// <summary>Replays the reports against one LOS folder in a child process; null answers were not scorable.</summary>
        public static Dictionary<string, bool> Replay(string dll, string losRoot, IList<string> keys, string work, string label)
        {
            Directory.CreateDirectory(work);
            string reports = Path.Combine(work, "reports.txt"), output = Path.Combine(work, label + ".txt");
            File.WriteAllLines(reports, keys);
            var info = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,
                $"--score-child \"{dll}\" \"{losRoot}\" \"{reports}\" \"{output}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            using (var p = Process.Start(info))
            {
                string error = p.StandardError.ReadToEnd();
                if (!p.WaitForExit(30 * 60 * 1000)) { SystemProbe.TryKill(p); throw new TimeoutException("LOS replay of " + label + " did not finish."); }
                if (p.ExitCode != 0) throw new InvalidOperationException("LOS replay of " + label + " failed: " + SystemProbe.Tail(error, 600));
            }
            var answers = new Dictionary<string, bool>();
            foreach (var line in File.ReadAllLines(output))
            {
                int tab = line.IndexOf('\t');
                if (tab > 0) answers[line.Substring(0, tab)] = line[tab + 1] == '1';
            }
            return answers;
        }

        public static Result Score(Dictionary<string, bool> server, int targets, string dll,
                                   IList<KeyValuePair<string, string>> roots, string serverLabel, string work)
        {
            var keys = server.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            var reports = keys.ToDictionary(k => k, LosReport.Parse);
            var r = new Result
            {
                Reports = keys.Count, Targets = targets, ServerLabel = serverLabel,
                ClientHidden = keys.Count(k => !reports[k].ClientSees),
                ServerAgrees = keys.Count(k => server[k] == reports[k].ClientSees),
                Zones = keys.Select(k => reports[k].Zone).Distinct().OrderBy(z => z).ToList()
            };
            var replay = new Dictionary<string, Dictionary<string, bool>>();
            foreach (var root in roots)
            {
                var a = Replay(dll, root.Value, keys, work, root.Key);
                replay[root.Key] = a;
                r.Scored[root.Key] = keys.Count(a.ContainsKey);
                r.Agrees[root.Key] = keys.Count(k => a.ContainsKey(k) && a[k] == reports[k].ClientSees);
            }
            if (serverLabel != null && replay.ContainsKey(serverLabel))
            {
                var s = replay[serverLabel];
                r.ReplayMatchesServer = keys.Count(k => s.ContainsKey(k) && s[k] == server[k]);
            }
            if (roots.Count == 2)
            {
                string a = roots[0].Key, b = roots[1].Key;
                var split = keys.Where(k => replay[a].ContainsKey(k) && replay[b].ContainsKey(k) && replay[a][k] != replay[b][k]).ToList();
                r.SetsDisagree = split.Count;
                r.ClientSidesWith[a] = split.Count(k => replay[a][k] == reports[k].ClientSees);
                r.ClientSidesWith[b] = split.Count(k => replay[b][k] == reports[k].ClientSees);
                foreach (var k in split)
                    r.Disagreements.Add(new Dictionary<string, object> { { "report", k }, { a, replay[a][k] }, { b, replay[b][k] } });
            }
            return r;
        }

        public static string ToJson(Result r) => new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(r);

        public static string Describe(Result r)
        {
            var s = new StringBuilder();
            s.AppendLine($"{r.Reports} distinct client LOS reports ({r.ClientHidden} hidden) on {r.Targets} targets in zones {string.Join(", ", r.Zones)}.");
            s.AppendLine($"Live server agreed with the client on {r.ServerAgrees} of {r.Reports}.");
            foreach (var label in r.Agrees.Keys)
                s.AppendLine($"Replay on {label}: agrees with the client on {r.Agrees[label]} of {r.Scored[label]} scorable.");
            if (r.ReplayMatchesServer.HasValue)
                s.AppendLine($"Replay on {r.ServerLabel} reproduces the server's own answer on {r.ReplayMatchesServer} of {r.Scored[r.ServerLabel]}.");
            if (r.ClientSidesWith.Count == 2)
                s.AppendLine($"The sets disagree on {r.SetsDisagree}; the client sides with " +
                             string.Join(" / ", r.ClientSidesWith.Select(p => $"{p.Key} {p.Value}")) + ".");
            return s.ToString();
        }
    }
}
