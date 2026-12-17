using System;
using System.ComponentModel;
using System.IO;
using System.Xml.Serialization;

namespace LosClientTester
{
    /// <summary>
    /// Everything a run needs, edited in the window's property grid and kept between runs in
    /// %LOCALAPPDATA%\ProjectWAR\LosClientTester\settings.xml. Empty paths are filled from the
    /// location of this executable (the repository's bin\Release) when a run starts.
    /// </summary>
    public sealed class TesterSettings
    {
        public static string SettingsPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProjectWAR", "LosClientTester", "settings.xml");

        [Category("Paths"), Description("The Release build to test. Empty: the folder this program runs from.")]
        public string BuildRoot { get; set; } = "";

        [Category("Paths"), Description("The repository: Database dumps and migrations, deps\\los and deps\\los-generated. Empty: two folders above the build.")]
        public string RepositoryRoot { get; set; } = "";

        [Category("Paths"), Description("The installed 1.4.8 client. Copied once to ClientRoot; never written to.")]
        public string ClientSource { get; set; } = @"C:\Users\Admin\Videos\Warhammer Online - Age of Reckoning";

        [Category("Paths"), Description("The tester's private copy of the client. Empty: %LOCALAPPDATA%\\ProjectWAR\\TestClient.")]
        public string ClientRoot { get; set; } = "";

        [Category("Paths"), Description("Folder holding mysqld.exe, mysql.exe and mysqladmin.exe. Empty: found from the running MySQL service.")]
        public string MySqlBin { get; set; } = "";

        [Category("Paths"), Description("7-Zip, used to unpack Database\\war_world.7z.")]
        public string SevenZip { get; set; } = @"C:\Program Files\7-Zip\7z.exe";

        [Category("Paths"), Description("Test spots: zone, minimap name and world position. Empty: tools\\playtest\\plans\\los-audit-spots.json.")]
        public string SpotsFile { get; set; } = "";

        [Category("Ports"), Description("Start of the tester's own port block: RPC clients base..+10, RPC +800, world +1300, launcher +2000, lobby +2048, patch +2080, APIs +3932/+3933. Every one must be free; the run refuses to start otherwise and never touches another port.")]
        public int PortBase { get; set; } = 26000;

        [Category("Run"), Description("Tab targets tried at each spot, turning between them.")]
        public int TurnsPerSpot { get; set; } = 6;

        [Category("Run"), Description("Fewest distinct client LOS reports for a pass.")]
        public int MinReports { get; set; } = 20;

        [Category("Run"), Description("Free memory (commit, GB) required before starting. Below it WorldServer can fail while loading zones.")]
        public double MinFreeMemoryGb { get; set; } = 24;

        [Category("Run"), Description("Game client window size in physical pixels.")]
        public int ClientWidth { get; set; } = 1600;

        [Category("Run"), Description("Game client window size in physical pixels.")]
        public int ClientHeight { get; set; } = 900;

        [Category("Run"), Description("Seconds to wait for each screen before the run fails.")]
        public int StepTimeoutSeconds { get; set; } = 180;

        [Category("Run"), Description("Keep the temporary server copy and database after the run, for diagnosis.")]
        public bool KeepWork { get; set; }

        public static TesterSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                    using (var stream = File.OpenRead(SettingsPath))
                        return (TesterSettings)new XmlSerializer(typeof(TesterSettings)).Deserialize(stream);
            }
            catch (InvalidOperationException) { }
            catch (IOException) { }
            return new TesterSettings();
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            using (var stream = File.Create(SettingsPath))
                new XmlSerializer(typeof(TesterSettings)).Serialize(stream, this);
        }

        /// <summary>A copy with every empty path filled in and every value range-checked.</summary>
        public TesterSettings Resolve()
        {
            var r = (TesterSettings)MemberwiseClone();
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            r.BuildRoot = Full(string.IsNullOrWhiteSpace(BuildRoot) ? exeDir : BuildRoot);
            r.RepositoryRoot = Full(string.IsNullOrWhiteSpace(RepositoryRoot) ? Path.Combine(r.BuildRoot, "..", "..") : RepositoryRoot);
            r.ClientRoot = Full(string.IsNullOrWhiteSpace(ClientRoot)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProjectWAR", "TestClient") : ClientRoot);
            r.SpotsFile = Full(string.IsNullOrWhiteSpace(SpotsFile)
                ? Path.Combine(r.RepositoryRoot, "tools", "playtest", "plans", "los-audit-spots.json") : SpotsFile);
            Require(File.Exists(Path.Combine(r.BuildRoot, "WorldServer.exe")), "No WorldServer.exe in BuildRoot " + r.BuildRoot);
            Require(File.Exists(Path.Combine(r.RepositoryRoot, "Database", "war_world.7z")), "No Database\\war_world.7z under RepositoryRoot " + r.RepositoryRoot);
            Require(File.Exists(r.SpotsFile), "Spots file not found: " + r.SpotsFile);
            Require(File.Exists(SevenZip), "7-Zip not found: " + SevenZip);
            Require(File.Exists(Path.Combine(r.ClientRoot, "WAR.exe")) || File.Exists(Path.Combine(ClientSource ?? "", "WAR.exe")),
                "No WAR.exe in ClientRoot or ClientSource.");
            Require(PortBase >= 1024 && PortBase <= 61000, "PortBase must be 1024 to 61000.");
            Require(TurnsPerSpot >= 1 && TurnsPerSpot <= 12, "TurnsPerSpot must be 1 to 12.");
            Require(MinReports >= 1 && MinReports <= 1000, "MinReports must be 1 to 1000.");
            Require(MinFreeMemoryGb >= 1 && MinFreeMemoryGb <= 256, "MinFreeMemoryGb must be 1 to 256.");
            Require(ClientWidth >= 800 && ClientWidth <= 3840 && ClientHeight >= 600 && ClientHeight <= 2160, "Client size must be 800x600 to 3840x2160.");
            Require(StepTimeoutSeconds >= 10 && StepTimeoutSeconds <= 600, "StepTimeoutSeconds must be 10 to 600.");
            return r;
        }

        static string Full(string path) => Path.GetFullPath(path).TrimEnd('\\');

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
