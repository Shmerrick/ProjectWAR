using System;
using System.Collections.Generic;
using System.Text;
using System.Reflection;
using System.Threading;

namespace FrameWork
{
    public class ConsoleMgr
    {
        public readonly Dictionary<string, IConsoleHandler> m_consoleHandlers = new Dictionary<string,IConsoleHandler>();

        private static ConsoleMgr Instance;
        private bool _IsRunning = true;
        private DateTime _start_time = DateTime.UtcNow;

        public static void Start()
        {
            if (Instance != null)
                return;

            Instance = new ConsoleMgr();

            try
            {
                Instance.LoadConsoleHandler();
            }
            catch (Exception e)
            {
                Log.Error("ConsoleMgr", "Can not load : " + e);
            }

            while (Instance._IsRunning)
            {
                string line;

                try
                {
                    line = Console.ReadLine();
                }
                catch
                {
                    // Closed console
                    break;
                }

                if ( line == null )
                {
                    break;
                }

                // A .NET Framework parent whose console is UTF-8 writes a byte-order mark into redirected
                // input as soon as the process starts. Decoded with this console's code page it is not
                // U+FEFF but e.g. "\u2229\u2557\u2510", and ".exit" would not be recognised behind it.
                line = StripByteOrderMark(line);

                if (line.StartsWith("."))
                {
                    line = line.Substring(1);

                    if (!Instance.ExecuteCommand(line))
                        Log.Error("ConsoleMgr", "Command not found");
                }else CleanLine(line.Length);
            }
        }

        private static string StripByteOrderMark(string line)
        {
            line = line.TrimStart('\uFEFF');
            string decodedMark;
            try { decodedMark = Console.InputEncoding.GetString(new byte[] { 0xEF, 0xBB, 0xBF }); }
            catch (System.IO.IOException) { return line; }
            return decodedMark.Length > 0 && line.StartsWith(decodedMark, StringComparison.Ordinal)
                ? line.Substring(decodedMark.Length)
                : line;
        }

        public static void CleanLine(int size)
        {
            // Only an interactive console has a cursor to move: with redirected input or no console
            // buffer (a service started without a window) this would throw and end the process.
            if (Console.IsInputRedirected || Console.IsOutputRedirected)
                return;
            string clear = new string(' ',size);
            Console.CursorLeft = 0;
            Console.CursorTop -= 1;
            Console.Write(clear);
            Console.CursorLeft = 0;
        }

        /// <summary>
        /// True once the <c>exit</c> command ended the console loop, as opposed to input simply ending.
        /// The services' Main methods check it and exit the process: their network and world threads
        /// are foreground threads, so returning from Main alone leaves the server running.
        /// </summary>
        public static bool ExitRequested { get; private set; }

        public static void Stop()
        {
            ExitRequested = true;
            Instance._IsRunning = false;
        }

        public static void WaitAndExit(int WaitTime)
        {
            NLog.LogManager.Flush();
            Thread.Sleep(WaitTime);
            Environment.Exit(0);
        }

        public static string GetUptime
        {
            get
            {
                DateTime Time = new DateTime(DateTime.UtcNow.Ticks - Instance._start_time.Ticks);
                return Time.ToString("T");
            }
        }

        public static void ListAllCommands()
        {
            if (Instance == null)
                return;

            Log.Info("ConsoleMgr", "Available Console Commands:");
            foreach (var handler in Instance.m_consoleHandlers)
            {
                var attribs = (ConsoleHandlerAttribute[])handler.Value.GetType().GetCustomAttributes(typeof(ConsoleHandlerAttribute), true);
                if (attribs.Length > 0)
                {
                    Log.Info("ConsoleMgr", "  ." + attribs[0].Command + " - " + attribs[0].Description);
                }
            }
        }

        private void LoadConsoleHandler()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Log.Dump("ConsoleMgr", "Attempting to load : " +  assembly.FullName);
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }
                catch (Exception)
                {
                    continue;
                }

                if (types == null)
                    continue;

                foreach (Type type in types)
                {
                    if (type == null)
                        continue;

                    // Pick up a class
                    if (type.IsClass != true)
                        continue;

                    object[] attrib = type.GetCustomAttributes(typeof(ConsoleHandlerAttribute), true);
                    if (attrib.Length <= 0)
                        continue;

                    var consoleHandlerAttribs =
                        (ConsoleHandlerAttribute[])type.GetCustomAttributes(typeof(ConsoleHandlerAttribute), true);

                    if (consoleHandlerAttribs.Length > 0)
                    {
                        RegisterHandler(consoleHandlerAttribs[0].Command, (IConsoleHandler)Activator.CreateInstance(type));
                    }
                }
            }

            ListAllCommands();
        }

        private void RegisterHandler(string command, IConsoleHandler Handler)
        {
            m_consoleHandlers.Add(command,Handler);
        }

        private bool ExecuteCommand(string line)
        {
            string command;
            List<string> args = new List<string>();

            int a = line.IndexOf(' ');

            if (a == -1)
                a = line.Length;

            command = line.Substring(0, a);
            line = line.Remove(0,a);

            if (command.Length <= 0)
                return false;
            
            IConsoleHandler Handler = null;

            if (!Instance.m_consoleHandlers.ContainsKey(command))
                return false;

            Handler = Instance.m_consoleHandlers[command];

            string[] Args = line.Split(' ');

            foreach (string str in Args)
                if( str.Length > 1 || (str.Length == 1 && str[0] != ' ') )
                    args.Add(str);

            var consoleHandlerAttribs = (ConsoleHandlerAttribute[])Handler.GetType().GetCustomAttributes(typeof(ConsoleHandlerAttribute), true);

            if (consoleHandlerAttribs[0].ArgCount != 0 && consoleHandlerAttribs[0].ArgCount > args.Count)
                Log.Error("ConsoleMgr", "Invalid parameter count : " + args.Count + " / " + consoleHandlerAttribs[0].ArgCount);
            else
            {
                try
                {
                    if (!Handler.HandleCommand(command, args))
                        Log.Error("ConsoleMgr", "Invalid command parameter !");
                }
                catch (Exception e)
                {
                    Log.Error("ConsoleMgr", e.ToString());
                }
            }

            return true;
        }

        static int GetInt(List<string> args)
        {
            if (args.Count <= 0)
                return -999;

           int result = int.Parse(args[0]);
           args.RemoveAt(0);

           return result;
        }

        static bool GetBool(List<string> args)
        {
            return GetInt(args) > 0;
        }

        static string GetTotalString(List<string> args, int num)
        {
            string Total = "";

            foreach (string str in args)
                Total = Total + " " + str;

            Total = Total.Remove(1);

            args.Clear();

            return Total;
        }

    }
}
