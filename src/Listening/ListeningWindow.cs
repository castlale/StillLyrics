using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class ListeningWindow : NativeFrame
    {
        private readonly ListeningHistory history;
        private readonly Action<bool> toggle;
        private readonly Timer refresh = new Timer { Interval = 3000 };
        private static readonly int[] Ranges = { 1, 7, 30, 0, -1 };
        private ListeningStats stats;
        private int revision = -1;
        private bool recording, busy, modifying;
        private DateTime today;

        internal ListeningWindow(ListeningHistory history, bool recording, Action<bool> toggle)
        {
            this.history = history;
            this.toggle = toggle;
            this.recording = recording;
            Text = "听歌统计 · 定格词岛";
            StartPosition = FormStartPosition.CenterScreen;
            ShowIcon = false;
            SuspendLayout();
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Paper;
            DoubleBuffered = true;
            ResizeRedraw = true;
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            var work = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min(Px(604), work.Width), Math.Min(Px(480), work.Height));
            Size = new Size(Math.Min(Px(924), work.Width - 50), Math.Min(Px(704), work.Height - 65));
            BuildPanel();
            Arrange();
            ResumeLayout(true);
            Resize += (s, e) => Arrange();
            Shown += (s, e) => { Reload(); refresh.Start(); };
            FormClosing += (s, e) =>
            {
                if (modifying && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };
            refresh.Tick += (s, e) =>
            {
                if (busy || !Enabled || WindowState == FormWindowState.Minimized || options.Visible ||
                    chart.Exploring || tables[tab].FirstDisplayedScrollingRowIndex > 0) return;
                if (revision != history.Revision || today != DateTime.Today) Reload();
            };
        }

        // An owned modeless window stays usable during playback and closes with its parent.
        private void OpenReports(object sender, EventArgs e)
        {
            var window = OwnedForms.OfType<ReportWindow>().FirstOrDefault();
            if (window == null)
            {
                try
                {
                    window = new ReportWindow(history);
                    window.Show(this);
                }
                catch (Exception)
                {
                    if (window != null) window.Dispose();
                    Notify("听歌报告未能打开，请重试。");
                    return;
                }
            }
            if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
            window.Activate();
        }

        private void SetCommands()
        {
            record.Text = recording ? "暂停记录" : "开始记录";
            state.Text = history.WriteError != null ? "记录保存失败" : recording ? "正在记录" : "记录已暂停";
            state.ForeColor = history.WriteError != null ? Warning : Color.FromArgb(170, 187, 208);
            hints.SetToolTip(state, history.WriteError ?? "听歌记录仅保存在本机");
            more.Enabled = reload.Enabled = emptyAction.Enabled = !busy;
            reports.Enabled = !modifying;
            foreach (var button in periods) button.Enabled = !modifying;
            save.Enabled = !busy && stats != null && stats.Plays.Count != 0;
        }

        private void ChangeRecording(object sender, EventArgs e)
        {
            if (busy) return;
            recording = !recording;
            toggle(recording);
            Reload();
        }

        private async void SaveLandscape(object sender, EventArgs e)
        {
            if (!save.Enabled) return;
            busy = true;
            SetCommands();
            foreach (var button in periods) button.Enabled = false;
            Notify("正在生成横图…");
            try
            {
                bool saved = await ArtworkRenderer.SaveLandscapeAsync(this, stats);
                if (!IsDisposed) Status(saved ? "听歌回顾已保存。" : "已取消保存。");
            }
            catch (Exception)
            {
                if (!IsDisposed) Notify("横图生成或保存失败，请检查写入权限或稍后重试。");
            }
            finally
            {
                busy = false;
                if (!IsDisposed) SetCommands();
            }
        }

        private void Status(string message)
        {
            Notify(history.WriteError ?? message);
        }

        private async void Reload(string message = null, bool reset = false)
        {
            if (busy || IsDisposed) return;
            busy = true;
            SetCommands();
            try
            {
                var read = history.ReadAsync();
                int snapshot = history.Revision;
                var entries = await read;
                if (IsDisposed) return;
                DateTime day = DateTime.Today;
                // A fast sequence of period changes needs only the last selection, on this same snapshot.
                while (true)
                {
                    int index = period;
                    var result = await Task.Run(() => new ListeningStats(entries, Ranges[index], day));
                    if (IsDisposed) return;
                    if (index != period) { reset = true; continue; }
                    today = day;
                    revision = snapshot;
                    Display(result, reset);
                    Status(message);
                    break;
                }
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                Display(null, true);
                Notify(ex is InvalidDataException ? ex.Message : "无法读取听歌记录，请检查存储目录。");
            }
            finally
            {
                busy = false;
                if (!IsDisposed) SetCommands();
            }
        }

        private void EmptyAction(object sender, EventArgs e)
        {
            if (stats == null) Reload();
            else if (Ranges[period] != -1) SelectPeriod(Ranges.Length - 1);
            else if (recording) Import(sender, e);
            else ChangeRecording(sender, e);
        }

        private async void Import(object sender, EventArgs e)
        {
            if (busy) return;
            refresh.Stop();
            try
            {
                using (var dialog = new OpenFileDialog { Filter = "Spotify 播放历史 (*.json)|*.json",
                    Title = "选择已解压的 Spotify 音乐播放历史 JSON 文件（可多选）", Multiselect = true,
                    RestoreDirectory = true })
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK && !IsDisposed)
                        await ChangeHistory(dialog.FileNames);
                }
            }
            finally { if (!IsDisposed) refresh.Start(); }
        }

        private async void ClearHistory(object sender, EventArgs e)
        {
            if (busy) return;
            refresh.Stop();
            try
            {
                if (MessageBox.Show(this, "将关闭记录并清空全部本机统计和已导入的历史。原始 Spotify 文件与歌词库会保留。此操作无法撤销。",
                    "清空听歌统计？", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                    != DialogResult.Yes || IsDisposed) return;
                if (recording) toggle(recording = false);
                await ChangeHistory(null);
            }
            finally { if (!IsDisposed) refresh.Start(); }
        }

        private async Task ChangeHistory(string[] files)
        {
            busy = modifying = true;
            SetCommands();
            Notify(files == null ? "正在清空…" : "正在核对播放记录…");
            string message;
            try
            {
                if (files == null)
                {
                    await history.ClearAsync();
                    if (IsDisposed) return;
                    foreach (var report in OwnedForms.OfType<ReportWindow>()) report.Close();
                    Display(new ListeningStats(new ListenEntry[0], -1, DateTime.Today), true);
                    message = "统计已清空，记录已关闭。";
                }
                else
                {
                    int count = await history.ImportAsync(files);
                    if (IsDisposed) return;
                    message = count == 0 ? "没有新增记录，请确认文件包含音乐播放历史。" :
                        "已导入 " + count.ToString("N0") + " 条原始记录，统计中已合并匹配的重叠播放。";
                }
                SelectPeriod(Ranges.Length - 1);
            }
            catch (Exception ex)
            {
                message = ex is InvalidDataException ? ex.Message : "操作未完成，请检查文件和目录权限。";
            }
            busy = modifying = false;
            if (!IsDisposed) Reload(message, true);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x02E0 && heading != null && !IsDisposed)
            {
                scale = (m.WParam.ToInt32() & 0xffff) / 96f;
                MinimumSize = new Size(Px(604), Px(480));
                Arrange();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                refresh.Dispose();
                options.Dispose();
                hints.Dispose();
                notice.Dispose();
                foreach (var f in new[] { small, heading, menuFont, brand }) if (f != null) f.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
