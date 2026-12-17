using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LosClientTester
{
    /// <summary>
    /// Settings on the left, the live log on the right. Start runs the full test; Check stack runs it
    /// without the client. Stop (or Ctrl+Shift+F12 from anywhere, even while the game has focus)
    /// cancels, and the run still closes everything it started.
    /// </summary>
    public sealed class TesterForm : Form
    {
        const int HotkeyId = 0x4C4F; // "LO"
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);

        readonly TesterSettings _settings = TesterSettings.Load();
        readonly PropertyGrid _grid = new PropertyGrid { Dock = DockStyle.Fill, PropertySort = PropertySort.Categorized, ToolbarVisible = false };
        readonly TextBox _log = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f), BackColor = Color.White };
        readonly Label _verdict = new Label { Dock = DockStyle.Top, Height = 36, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 12f, FontStyle.Bold), Padding = new Padding(8, 0, 0, 0), Text = "Ready" };
        readonly Button _start = new Button { Text = "Start test", AutoSize = true };
        readonly Button _check = new Button { Text = "Check stack only", AutoSize = true };
        readonly Button _stop = new Button { Text = "Stop", AutoSize = true, Enabled = false };
        readonly Button _open = new Button { Text = "Open report", AutoSize = true, Enabled = false };
        CancellationTokenSource _cancel;
        string _reportDir;

        public TesterForm()
        {
            Text = "ProjectWAR LOS client tester";
            Size = new Size(1300, 800);
            StartPosition = FormStartPosition.CenterScreen;
            _grid.SelectedObject = _settings;

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(4) };
            buttons.Controls.AddRange(new Control[] { _start, _check, _stop, _open });
            var notice = new Label
            {
                Dock = DockStyle.Top, AutoSize = false, Height = 64, Padding = new Padding(6),
                Text = "Start takes over the desktop for about 10-15 minutes: the game window is driven by reading the screen. " +
                       "Leave the mouse and keyboard alone. Ctrl+Shift+F12 stops the run from anywhere. " +
                       "Everything runs on its own port block and a throwaway database."
            };
            var left = new Panel { Dock = DockStyle.Fill };
            left.Controls.Add(_grid);
            left.Controls.Add(notice);
            left.Controls.Add(buttons);
            var right = new Panel { Dock = DockStyle.Fill };
            right.Controls.Add(_log);
            right.Controls.Add(_verdict);
            var split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 430 };
            split.Panel1.Controls.Add(left);
            split.Panel2.Controls.Add(right);
            Controls.Add(split);

            _start.Click += (s, e) => Begin(true);
            _check.Click += (s, e) => Begin(false);
            _stop.Click += (s, e) => RequestStop();
            _open.Click += (s, e) => { if (_reportDir != null) Process.Start("explorer.exe", "\"" + _reportDir + "\""); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterHotKey(Handle, HotkeyId, 0x0002 | 0x0004 | 0x4000, (uint)Keys.F12); // Ctrl+Shift, no repeat
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            UnregisterHotKey(Handle, HotkeyId);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && (int)m.WParam == HotkeyId) RequestStop(); // WM_HOTKEY
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_cancel != null)
            {
                e.Cancel = true;
                RequestStop();
                MessageBox.Show(this, "Stopping the run; the window closes when cleanup has finished.", Text);
                return;
            }
            try { _settings.Save(); } catch (IOException) { }
            base.OnFormClosing(e);
        }

        void RequestStop()
        {
            if (_cancel == null) return;
            _cancel.Cancel();
            Append("Stop requested; closing everything the run started.");
            ShowWindow();
        }

        void Append(string line)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Append), line); return; }
            _log.AppendText(line + Environment.NewLine);
        }

        void ShowWindow()
        {
            if (InvokeRequired) { BeginInvoke(new Action(ShowWindow)); return; }
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        void Begin(bool withClient)
        {
            TesterSettings resolved;
            try { resolved = _settings.Resolve(); _settings.Save(); }
            catch (Exception e) { MessageBox.Show(this, e.Message, "Settings"); return; }
            if (withClient && MessageBox.Show(this,
                    "The test will now take over the desktop for about 10-15 minutes.\n\nLeave the mouse and keyboard alone. Ctrl+Shift+F12 stops it.",
                    Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;

            _cancel = new CancellationTokenSource();
            var token = _cancel.Token;
            _log.Clear();
            _verdict.Text = withClient ? "Running the full test" : "Checking the server stack";
            _verdict.BackColor = Color.LightGoldenrodYellow;
            _start.Enabled = _check.Enabled = _open.Enabled = false;
            _grid.Enabled = false;
            _stop.Enabled = true;

            var run = new AuditRun(resolved, withClient, Append, token)
            {
                OnClientStarting = () => BeginInvoke(new Action(() => WindowState = FormWindowState.Minimized)),
                OnClientFinished = ShowWindow
            };
            Task.Run(() => run.Execute()).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                _reportDir = run.ReportDir;
                string verdict;
                if (t.IsFaulted)
                {
                    var error = t.Exception.GetBaseException();
                    verdict = error is OperationCanceledException ? "STOPPED" : "FAIL: " + error.Message;
                    _verdict.BackColor = error is OperationCanceledException ? Color.LightGray : Color.MistyRose;
                }
                else
                {
                    verdict = t.Result;
                    _verdict.BackColor = Color.Honeydew;
                }
                _verdict.Text = verdict;
                Append(verdict);
                if (_reportDir != null)
                    try { File.WriteAllText(Path.Combine(_reportDir, "tester.log"), _log.Text); } catch (IOException) { }
                _cancel.Dispose();
                _cancel = null;
                _start.Enabled = _check.Enabled = true;
                _open.Enabled = _reportDir != null;
                _grid.Enabled = true;
                _stop.Enabled = false;
                ShowWindow();
            })));
        }
    }
}
