using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LosClientTester
{
    static class Program
    {
        /// <summary>
        /// No arguments: the window. "--run" runs the full test with the saved settings and no window
        /// (for Task Scheduler); "--check-stack" runs everything except the client. Both write
        /// tester.log in the report folder and exit 0 on a pass, 1 on a failure.
        /// "--score-child dll root reports output" is internal: one LOS folder per process.
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 5 && args[0] == "--score-child")
            {
                try { return NativeLos.ScoreChild(args[1], args[2], args[3], args[4]); }
                catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            }
            if (args.Length == 1 && (args[0] == "--run" || args[0] == "--check-stack"))
                return Headless(args[0] == "--run");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TesterForm());
            return 0;
        }

        static int Headless(bool withClient)
        {
            var log = new StringBuilder();
            // Written as it happens, so a run can be followed while the game owns the screen.
            string live = Path.Combine(Path.GetDirectoryName(TesterSettings.SettingsPath), "last-run.log");
            Directory.CreateDirectory(Path.GetDirectoryName(live));
            File.WriteAllText(live, "");
            Action<string> write = line =>
            {
                lock (log)
                {
                    log.AppendLine(line);
                    File.AppendAllText(live, line + Environment.NewLine);
                }
            };
            AuditRun run = null;
            try
            {
                run = new AuditRun(TesterSettings.Load().Resolve(), withClient, write, CancellationToken.None);
                write(run.Execute());
                return 0;
            }
            catch (Exception e)
            {
                write("FAIL: " + e.Message);
                return 1;
            }
            finally
            {
                string folder = run?.ReportDir ?? Path.GetDirectoryName(TesterSettings.SettingsPath);
                Directory.CreateDirectory(folder);
                File.AppendAllText(Path.Combine(folder, "tester.log"), log.ToString());
            }
        }
    }
}
