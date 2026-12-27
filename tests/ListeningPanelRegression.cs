using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal static class ListeningPanelRegression
    {
        // Run on the STA thread, which also dispatches control messages and history continuations.
        private static void Until(Func<bool> done, string step, int timeout = 10000)
        {
            var clock = Stopwatch.StartNew();
            var context = SynchronizationContext.Current;
            while (!done())
            {
                if (clock.ElapsedMilliseconds >= timeout)
                    throw new TimeoutException("Listening panel: " + step);
                Application.DoEvents();
                // Outside Application.Run, DoEvents can uninstall the WinForms context.
                // The next native control event must still resume on this STA thread.
                if (context is WindowsFormsSynchronizationContext && SynchronizationContext.Current != context)
                    SynchronizationContext.SetSynchronizationContext(context);
                Thread.Sleep(12);
            }
        }

        private static T Complete<T>(Task<T> task, string step)
        {
            Until(() => task.IsCompleted, step);
            return task.GetAwaiter().GetResult();
        }

        internal static void Seed(ListeningHistory history, string root)
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "history.json");
            var today = DateTime.Today;
            Func<int, string> item = days =>
                "{\"artistName\":\"Artist " + days + "\",\"trackName\":\"Song " + days +
                "\",\"msPlayed\":60000,\"endTime\":\"" +
                today.AddDays(-days).AddHours(12).ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "\"}";
            File.WriteAllText(path, "[" + item(1) + "," + item(10) + "]");
            if (Complete(history.ImportAsync(new[] { path }), "seed history") != 2)
                throw new InvalidOperationException("Listening panel fixture import");
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr key, IntPtr flags);

        private static T ControlByName<T>(Control parent, string name) where T : Control
        {
            return (T)parent.Controls.Find(name, true).Single();
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();

        internal static void CheckFramePainting()
        {
            // DrawToBitmap omits the sizing border that Windows can paint over
            // a full-client window. Compare actual edge pixels to the interior.
            using (var frame = new NativeFrame { TopMost = true, ShowInTaskbar = false,
                BackColor = Color.FromArgb(13, 26, 44), StartPosition = FormStartPosition.CenterScreen,
                Size = new Size(320, 160) })
            using (var image = new Bitmap(frame.Width, frame.Height))
            using (var graphics = Graphics.FromImage(image))
            {
                frame.Show();
                frame.Refresh();
                Action read = () => {
                    DwmFlush();
                    graphics.CopyFromScreen(frame.Location, Point.Empty, image.Size);
                };
                int x = image.Width / 2, y = image.Height / 2;
                Until(() => { read(); return image.GetPixel(x,y).ToArgb() == frame.BackColor.ToArgb(); },
                    "visible desktop test window");
                foreach (int activation in new[] { 0, 1 })
                {
                    SendMessage(frame.Handle, 0x0086, (IntPtr)activation, IntPtr.Zero);
                    SendMessage(frame.Handle, 0x0085, (IntPtr)1, IntPtr.Zero);
                    read();
                    int expected = image.GetPixel(x,y).ToArgb();
                    for (int i = 1; i <= 7; i++)
                        if (image.GetPixel(i,y).ToArgb() != expected || image.GetPixel(image.Width-1-i,y).ToArgb() != expected ||
                            image.GetPixel(x,i).ToArgb() != expected || image.GetPixel(x,image.Height-1-i).ToArgb() != expected)
                            throw new InvalidOperationException("System border painted over client, active=" + activation);
                }
            }
            Console.WriteLine("Native frame: desktop pixels on four edges passed after deactivation and reactivation.");
        }

        private static void CheckFrame(Form window)
        {
            var client = window.RectangleToScreen(window.ClientRectangle);
            if (window.Bounds != client)
                throw new InvalidOperationException("An extra system frame surrounds " + window.Text + " " +
                    window.Bounds + " vs " + client);
            var close = ControlByName<Button>(window, "FrameClose");
            if (!close.Visible || close.Right != window.ClientSize.Width)
                throw new InvalidOperationException("Missing integrated window controls: " + window.Text);
            var drag = window.PointToScreen(new System.Drawing.Point(20, close.Top + close.Height / 2));
            var position = new IntPtr((drag.Y << 16) | (drag.X & 0xffff));
            if (SendMessage(window.Handle, 0x0084, IntPtr.Zero, position) != (IntPtr)2)
                throw new InvalidOperationException("Missing header drag region: " + window.Text);
        }

        private static void CheckTimeline(ListeningChart chart)
        {
            var start = DateTime.Today.AddDays(-6);
            var keys = new[] { Keys.Home, Keys.Right, Keys.End, Keys.Escape };
            var offsets = new[] { 0, 1, 6, 5 };
            for (int i = 0; i < keys.Length; i++)
            {
                SendMessage(chart.Handle, 0x0100, (IntPtr)keys[i], IntPtr.Zero);
                if (!chart.AccessibleName.Contains(start.AddDays(offsets[i]).ToString("MM.dd")))
                    throw new InvalidOperationException("Timeline keyboard navigation: " + keys[i]);
            }
        }

        private static void CheckReports(Form window)
        {
            var open = ControlByName<Button>(window, "Reports");
            open.PerformClick();
            Until(() => window.OwnedForms.OfType<ReportWindow>().Any(), "open report window");
            var reports = window.OwnedForms.OfType<ReportWindow>().Single();
            CheckFrame(reports);
            var period = ControlByName<ComboBox>(reports, "Period");
            var choice = ControlByName<ComboBox>(reports, "Choice");
            Until(() => period.SelectedIndex >= 0 && choice.Items.Count >= 2, "report from local history", 22000);
            open.PerformClick();
            if (window.OwnedForms.OfType<ReportWindow>().Single() != reports)
                throw new InvalidOperationException("Duplicate report window");
            reports.Close();
            Console.WriteLine("Native listening reports: history and single-window reuse passed.");
        }

        internal static void Exercise(Form window, bool enable)
        {
            // Earlier checks may already have run a temporary message loop.
            var previous = SynchronizationContext.Current;
            if (!(previous is WindowsFormsSynchronizationContext))
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            try { ExerciseControls(window, enable); }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }

        private static void ExerciseControls(Form window, bool enable)
        {
            var songs = ControlByName<DataGridView>(window, "Songs");
            var save = ControlByName<Button>(window, "SaveLandscape");
            var more = ControlByName<Button>(window, "More");
            var recording = ControlByName<Label>(window, "Recording");
            Until(() => songs.RowCount == 2 && save.Enabled, "load all local entries");
            CheckFrame(window);

            if (enable)
            {
                Func<int, Button> period = i => ControlByName<Button>(window, "Period" + i);
                Func<int, Button> tabs = i => ControlByName<Button>(window, "Tab" + i);
                period(0).PerformClick();
                var empty = ControlByName<Button>(window, "EmptyAction");
                Until(() => songs.RowCount == 0 && empty.Visible && empty.Enabled && !save.Enabled, "today is empty");
                if (empty.Text != "查看全部记录" || empty.Width < 3 * empty.Height || !empty.Parent.ClientRectangle.Contains(empty.Bounds))
                    throw new InvalidOperationException("Empty period action must fit its label and the timeline");
                empty.PerformClick();
                Until(() => songs.RowCount == 2 && save.Enabled && period(4).AccessibleDescription == "当前选择", "return to all records");
                period(2).PerformClick();
                period(3).PerformClick();
                period(1).PerformClick();
                Until(() => songs.RowCount == 1 && save.Enabled, "latest period after rapid changes");
                CheckTimeline(ControlByName<ListeningChart>(window, "Timeline"));

                string[] names = { "Songs", "Artists", "Plays" };
                for (int tab = 0; tab < names.Length; tab++)
                {
                    tabs(tab).PerformClick();
                    var table = ControlByName<DataGridView>(window, names[tab]);
                    string item = tab == 1 ? "Artist 1" : "Song 1";
                    Until(() => table.Visible && table.VirtualMode && table.RowCount == 1 &&
                        (string)table[1, 0].Value == item, "native table " + names[tab]);
                    if (tab == 2 && (table[0, 0].ToolTipText.Length != 19 || table[1, 0].ToolTipText != item))
                        throw new InvalidOperationException("Missing full playback title or timestamp");
                }
                SendMessage(tabs(2).Handle, 0x0100, (IntPtr)Keys.Right, IntPtr.Zero);
                Until(() => songs.Visible && tabs(0).TabStop, "wrap tabs with keyboard");
                SendMessage(tabs(0).Handle, 0x0100, (IntPtr)Keys.End, IntPtr.Zero);
                Until(() => tabs(2).TabStop, "last tab with keyboard");
                ControlByName<Button>(window, "Refresh").PerformClick();
                Until(() => save.Enabled && period(1).AccessibleDescription == "当前选择" && tabs(2).AccessibleDescription == "当前选择", "refresh current view");
                CheckReports(window);
            }

            string action = enable ? "开始记录" : "暂停记录";
            more.PerformClick();
            var options = more.ContextMenuStrip;
            var command = options.Items["Record"];
            if (!options.Visible || command == null || command.Text != action)
                throw new InvalidOperationException("Missing listening command: " + action);
            command.PerformClick();
            options.Close();
            string next = enable ? "暂停记录" : "开始记录";
            string status = enable ? "正在记录" : "记录已暂停";
            Until(() => more.Enabled && command.Text == next && recording.Text == status, "complete " + action);
            Console.WriteLine("Native listening panel: " + action + (enable ? ", periods, empty state, timeline, virtual tables and refresh passed." : " passed."));
        }
    }
}
