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
                    // The test harness closes input after the two strings, so it can be read whole. A .NET
                    // Framework parent with a UTF-8 console writes a byte-order mark first; skip it, or
                    // its first byte would be read as the user name's length.
                    var buffer = new MemoryStream();
                    using (Stream stdin = Console.OpenStandardInput())
                        stdin.CopyTo(buffer);
                    byte[] bytes = buffer.ToArray();
                    int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
                    using (var input = new BinaryReader(new MemoryStream(bytes, start, bytes.Length - start)))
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
