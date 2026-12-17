using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace LosClientTester
{
    public enum StepAction { Observe, Click, Key, GmCommand }

    /// <summary>
    /// One thing to see, then one thing to do. The step waits until Text is on screen exactly once
    /// (any number of times for Observe), Guard is also on screen, and Absent is not; with SettleMs it
    /// must stay that way that long. Then it acts, at Point (fractions of the window) if given, else at
    /// the text. Region limits where Text may be found: [left, top, right, bottom] in fractions.
    /// </summary>
    public sealed class VisionStep
    {
        public string Text, Guard, Absent, Key, Command;
        public double[] Region, Point;
        public StepAction Action;
        public int SettleMs, Milliseconds;
        /// <summary>Keep the frame this step acted on; others are kept only when a step fails.</summary>
        public bool SaveFrame;
        /// <summary>When a click has no effect, repeat from this step (0-based) instead of the click itself.</summary>
        public int? RetryFrom;
    }

    public sealed class TestSpot
    {
        public int zone, x, y, z;
        public string name;
    }

    public static class AuditPlan
    {
        static readonly double[] ZoneName = { 0.4, 0, 1, 0.4 };

        public static List<TestSpot> LoadSpots(string path)
        {
            var file = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
            var spots = new JavaScriptSerializer().ConvertToType<List<TestSpot>>(file["spots"]);
            if (spots.Count == 0 || spots.Count > 40) throw new InvalidOperationException("The spots file needs 1 to 40 spots.");
            foreach (var s in spots)
                if (s.zone <= 0 || string.IsNullOrWhiteSpace(s.name) || s.x <= 0 || s.y <= 0)
                    throw new InvalidOperationException("Every spot needs a zone, a minimap name and a world position.");
            return spots;
        }

        /// <summary>
        /// Create an Orc on the race and career screens (by their models' positions), enter Norsca, turn
        /// on the server's LOS audit, then at each spot teleport, wait for the minimap to name the zone,
        /// and cycle Tab targets while turning so the client reports its own LOS verdict for each.
        /// </summary>
        public static List<VisionStep> Build(List<TestSpot> spots, int turns)
        {
            const string start = "Norsca";
            var steps = new List<VisionStep>
            {
                new VisionStep { Text = "Choose a Race", Guard = "Greenskins", Action = StepAction.Click, Point = new[] { 0.76, 0.74 }, SaveFrame = true },
                new VisionStep { Text = "Choose a Career", Action = StepAction.Click, Point = new[] { 0.59, 0.71 }, SettleMs = 1800 },
                new VisionStep { Text = "Archetype", Guard = "Choose a Career", Action = StepAction.Click, Point = new[] { 0.186, 0.924 } },
                new VisionStep { Text = "Random Name", Guard = "Done", Action = StepAction.Click },
                new VisionStep { Text = "Done", Guard = "Random Name", Action = StepAction.Click, SaveFrame = true, RetryFrom = 3 }, // a taken name: roll another
                new VisionStep { Text = "Play", Guard = "Servers", Action = StepAction.Click, SaveFrame = true },
                new VisionStep { Text = start, Absent = "Loading", Region = ZoneName, Action = StepAction.Observe, SettleMs = 3000, SaveFrame = true },
                new VisionStep { Text = start, Region = ZoneName, Action = StepAction.GmCommand, Command = ".invincible" },
                new VisionStep { Text = start, Region = ZoneName, Action = StepAction.GmCommand, Command = ".losaudit" },
                new VisionStep { Text = "LOS audit on", Action = StepAction.Observe, SaveFrame = true },
            };
            string here = start;
            foreach (var spot in spots)
            {
                steps.Add(new VisionStep { Text = here, Region = ZoneName, Action = StepAction.GmCommand,
                    Command = $".teleport map {spot.zone} {spot.x} {spot.y} {spot.z}" });
                steps.Add(new VisionStep { Text = spot.name, Absent = "Loading", Region = ZoneName, Action = StepAction.Observe, SettleMs = 5000, SaveFrame = true });
                for (int t = 0; t < turns; t++)
                {
                    steps.Add(new VisionStep { Text = spot.name, Region = ZoneName, Action = StepAction.Key, Key = "Tab", Milliseconds = 60 });
                    steps.Add(new VisionStep { Text = spot.name, Region = ZoneName, Action = StepAction.Observe, SettleMs = 3500 });
                    steps.Add(new VisionStep { Text = spot.name, Region = ZoneName, Action = StepAction.Key, Key = "D", Milliseconds = 450 });
                }
                here = spot.name;
            }
            steps.Add(new VisionStep { Text = here, Region = ZoneName, Action = StepAction.GmCommand, Command = ".losaudit" });
            steps.Add(new VisionStep { Text = "LOS audit off", Action = StepAction.Observe, SaveFrame = true });
            return steps;
        }
    }

    /// <summary>
    /// Runs a plan against the live WAR window, logging every step to vision.jsonl. Every capture first
    /// puts the window back in the middle of the screen (the client moves it between screens) and takes
    /// the foreground back if something else has it. A click is checked: if the next step's text has not
    /// appeared ten seconds later and the clicked screen is still showing, the click is repeated (from
    /// RetryFrom when set), up to three times. The last eight frames are kept and written out whenever
    /// a run fails or is stopped, so the screen it was stuck on is always in the report.
    /// </summary>
    public sealed class VisionDriver
    {
        const int RecentFrames = 8, ClickAttempts = 3, ClickEffectSeconds = 10, StatusEverySeconds = 15;

        readonly Process _game;
        readonly string _reportDir;
        readonly int _stepTimeoutSeconds;
        readonly Action<string> _log;
        readonly CancellationToken _cancel;
        readonly WindowsOcr _ocr = new WindowsOcr();
        readonly int _ownPid = Process.GetCurrentProcess().Id;
        readonly Queue<KeyValuePair<string, Bitmap>> _recent = new Queue<KeyValuePair<string, Bitmap>>();
        Stopwatch _lastFocus;
        int _captures;

        public VisionDriver(Process game, string reportDir, int stepTimeoutSeconds, Action<string> log, CancellationToken cancel)
        {
            _game = game; _reportDir = reportDir; _stepTimeoutSeconds = stepTimeoutSeconds; _log = log; _cancel = cancel;
        }

        static int KeyCode(string key)
        {
            switch (key)
            {
                case "Tab": return 9;
                case "Space": return 32;
                case "Escape": return 27;
                case "Enter": return 13;
                default:
                    if (key.Length == 1 && char.IsLetterOrDigit(key[0])) return char.ToUpperInvariant(key[0]);
                    throw new ArgumentException("Unsupported key " + key);
            }
        }

        /// <summary>One recognized frame, or null while WAR is not yet the foreground window.</summary>
        OcrFrame Capture(int step, DateTime deadline, out Bitmap bitmap)
        {
            bitmap = null;
            _cancel.ThrowIfCancellationRequested();
            string placed = GameWindow.KeepCentered(_game);
            if (placed != null) _log(placed);
            try { bitmap = GameWindow.CaptureVisible(_game); }
            catch (InvalidOperationException e) when (e.Message == GameWindow.NotForeground)
            {
                // An unattended run owns the desktop until it ends, so take the game back, except from
                // this tester's own window: that is how the user reaches Stop.
                int owner = GameWindow.ForegroundProcessId();
                if (DateTime.UtcNow >= deadline)
                    throw new InvalidOperationException($"Step {step}: WAR lost the foreground (to PID {owner}) and did not get it back.");
                if (owner != _ownPid && (_lastFocus == null || _lastFocus.ElapsedMilliseconds >= 2000))
                {
                    _lastFocus = Stopwatch.StartNew();
                    GameWindow.Activate(_game);
                }
                Thread.Sleep(350);
                return null;
            }
            _recent.Enqueue(new KeyValuePair<string, Bitmap>($"recent-step{step:D3}-{++_captures:D5}.png", bitmap));
            while (_recent.Count > RecentFrames) _recent.Dequeue().Value.Dispose();
            return _ocr.Read(bitmap);
        }

        void SaveRecent()
        {
            foreach (var frame in _recent)
                try { frame.Value.Save(Path.Combine(_reportDir, frame.Key), ImageFormat.Png); }
                catch (Exception e) when (e is IOException || e is System.Runtime.InteropServices.ExternalException) { }
        }

        static string Visible(OcrFrame frame) =>
            string.Join(" | ", frame.Lines.Select(l => string.Join(" ", l.Select(w => w.Text))).Where(t => t.Length > 1).Take(14));

        static bool Shows(OcrFrame frame, VisionStep step) =>
            WindowsOcr.Find(frame, step.Text, step.Region).Count > 0 &&
            (step.Guard == null || WindowsOcr.Find(frame, step.Guard, null).Count > 0);

        /// <summary>Waits until the step's screen conditions hold; returns the frame and target point to act on.</summary>
        Bitmap WaitFor(VisionStep step, int number, out Point target)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(_stepTimeoutSeconds);
            var status = Stopwatch.StartNew();
            Stopwatch stable = null;
            Point? lastHit = null;
            while (true)
            {
                Bitmap bitmap;
                var frame = Capture(number, deadline, out bitmap);
                if (frame == null) { stable = null; continue; }
                var hits = WindowsOcr.Find(frame, step.Text, step.Region);
                bool matched = hits.Count == 1 || (step.Action == StepAction.Observe && hits.Count > 0);
                // A click waits until its target holds still across two frames: screens slide in, and a
                // button read mid-animation is clicked where it was, not where it ends.
                if (step.Action == StepAction.Click && matched)
                {
                    bool still = lastHit.HasValue && Math.Abs(lastHit.Value.X - hits[0].X) <= 3 && Math.Abs(lastHit.Value.Y - hits[0].Y) <= 3;
                    lastHit = hits[0];
                    if (!still) matched = false;
                }
                else if (!matched) lastHit = null;
                if (matched && (step.Guard == null || WindowsOcr.Find(frame, step.Guard, null).Count > 0) &&
                    (step.Absent == null || WindowsOcr.Find(frame, step.Absent, null).Count == 0))
                {
                    if (stable == null) stable = Stopwatch.StartNew();
                    if (stable.ElapsedMilliseconds >= step.SettleMs)
                    {
                        target = step.Point != null
                            ? new Point((int)Math.Floor(step.Point[0] * bitmap.Width), (int)Math.Floor(step.Point[1] * bitmap.Height))
                            : hits[0];
                        return bitmap;
                    }
                }
                else stable = null;
                if (status.Elapsed.TotalSeconds >= StatusEverySeconds)
                {
                    status.Restart();
                    _log($"Step {number}: still waiting for '{step.Text}' ({hits.Count} found). Screen shows: {Visible(frame)}");
                }
                if (DateTime.UtcNow >= deadline)
                    throw new TimeoutException($"Step {number}: timed out waiting for '{step.Text}'" +
                        (step.Guard != null ? $" with '{step.Guard}'" : "") + (step.Absent != null ? $" and no '{step.Absent}'" : "") +
                        $". Screen shows: {Visible(frame)}");
                Thread.Sleep(350);
            }
        }

        /// <summary>After a click: true once the next step's screen shows, false if the clicked screen is still there.</summary>
        bool ClickTookEffect(VisionStep clicked, VisionStep next, int number)
        {
            var deadline = DateTime.UtcNow.AddSeconds(ClickEffectSeconds);
            OcrFrame last = null;
            while (DateTime.UtcNow < deadline)
            {
                Bitmap bitmap;
                var frame = Capture(number, deadline.AddSeconds(_stepTimeoutSeconds), out bitmap);
                if (frame != null)
                {
                    last = frame;
                    if (Shows(frame, next)) return true;
                }
                Thread.Sleep(350);
            }
            // Neither screen (a loading screen, say): let the next step's own wait decide.
            return last == null || !WindowsOcr.Find(last, clicked.Text, clicked.Region).Any();
        }

        public void Run(List<VisionStep> steps)
        {
            string log = Path.Combine(_reportDir, "vision.jsonl");
            var json = new JavaScriptSerializer();
            var attempts = new int[steps.Count];
            try
            {
                for (int i = 0; i < steps.Count; i++)
                {
                    var step = steps[i];
                    string frameName = $"step-{i + 1:D3}.png";
                    Point target;
                    var bitmap = WaitFor(step, i + 1, out target);
                    if (step.SaveFrame) bitmap.Save(Path.Combine(_reportDir, frameName), ImageFormat.Png);
                    switch (step.Action)
                    {
                        case StepAction.Click: GameWindow.Click(_game, target.X, target.Y, bitmap.Size); break;
                        case StepAction.Key: GameWindow.HoldKey(_game, KeyCode(step.Key), step.Milliseconds); break;
                        case StepAction.GmCommand: GameWindow.GmCommand(_game, step.Command); break;
                    }
                    attempts[i]++;
                    File.AppendAllText(log, json.Serialize(new Dictionary<string, object> {
                        { "time", DateTimeOffset.Now.ToString("o") }, { "step", i + 1 }, { "attempt", attempts[i] }, { "text", step.Text },
                        { "action", step.Action.ToString() }, { "key", step.Key }, { "command", step.Command },
                        { "x", target.X }, { "y", target.Y }, { "frame", step.SaveFrame ? frameName : null } }) + Environment.NewLine);
                    if (step.Action != StepAction.Observe || step.SaveFrame)
                        _log($"Step {i + 1}/{steps.Count}: {Describe(step)} at {target.X},{target.Y}" + (attempts[i] > 1 ? $" (attempt {attempts[i]})" : ""));
                    if (step.Action == StepAction.Click && i + 1 < steps.Count && !ClickTookEffect(step, steps[i + 1], i + 1))
                    {
                        if (attempts[i] >= ClickAttempts)
                            throw new InvalidOperationException($"Step {i + 1}: clicking '{step.Text}' had no effect after {ClickAttempts} attempts.");
                        int from = step.RetryFrom ?? i;
                        _log($"Step {i + 1}: the click did not lead to '{steps[i + 1].Text}'; repeating from step {from + 1}.");
                        i = from - 1;
                        continue;
                    }
                    Thread.Sleep(300);
                }
            }
            catch
            {
                SaveRecent();
                throw;
            }
            finally
            {
                foreach (var frame in _recent) frame.Value.Dispose();
                _recent.Clear();
            }
        }

        static string Describe(VisionStep s)
        {
            switch (s.Action)
            {
                case StepAction.Click: return "clicked " + (s.Point != null ? "at the model for '" + s.Text + "'" : "'" + s.Text + "'");
                case StepAction.Key: return "pressed " + s.Key;
                case StepAction.GmCommand: return "typed " + s.Command;
                default: return "saw '" + s.Text + "'";
            }
        }
    }
}
