using System;
using System.IO;
using System.Windows.Forms;

namespace Launcher
{
    /// <summary>
    /// Bootstraps the Windows Forms launcher application.
    /// </summary>
    internal static class Program
    {
        /// <summary>
        /// Starts the launcher UI message loop.
        /// </summary>
        /// <param name="args">Command-line arguments supplied to the launcher.</param>
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var form = new LauncherForm())
            {
                if (args.Length == 1 && args[0] == "--local-playtest-login")
                {
                    if (!Console.IsInputRedirected)
                        return;
                    using (var input = new BinaryReader(Console.OpenStandardInput()))
                    {
                        string user = input.ReadString();
                        string password = input.ReadString();
                        form.Shown += async (sender, e) => await form.LoginLocallyAsync(user, password);
                    }
                }
                Application.Run(form);
            }
        }
    }
}
