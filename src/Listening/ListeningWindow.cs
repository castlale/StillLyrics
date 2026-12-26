using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class ListeningWindow : Form
    {
        private readonly ListeningHistory history;
        private readonly Action<bool> toggle;
        private ListeningChart chart;
        private DataGridView grid;
        private readonly Timer refresh = new Timer { Interval = 3000 };
        private Label dates, status;
        private Button record, import, clear;
        private Button[] periods, tabs;
        private Font heading, normal;
        private static readonly int[] Ranges = { 1, 7, 30, 0, -1 };
        private static readonly Color Surface = Color.FromArgb(27, 31, 34);
        private static readonly Color ControlColor = Color.FromArgb(43, 50, 53);
        private List<ListenEntry> rows = new List<ListenEntry>();
        private ListeningStats stats;
        private int period = 4, tab, revision = -1, request;
        private bool recording, busy, modifying;
        private DateTime today;

        // An owned modeless window stays usable during playback and closes with its parent.
        private void OpenReports()
        {
            var reports = OwnedForms.OfType<ReportWindow>().FirstOrDefault();
            if (reports == null)
            {
                reports = new ReportWindow(history);
                try { reports.Show(this); }
                catch { reports.Dispose(); throw; }
            }
            if (reports.WindowState == FormWindowState.Minimized) reports.WindowState = FormWindowState.Normal;
            reports.Activate();
        }

        private void CloseReports()
        {
            foreach (var reports in OwnedForms.OfType<ReportWindow>()) reports.Close();
        }

        internal ListeningWindow(ListeningHistory history, bool recording, Action<bool> toggle)
        {
            this.history = history;
            this.toggle = toggle;
            this.recording = recording;
            Text = "听歌统计 · 定格词岛";
            StartPosition = FormStartPosition.CenterScreen;
            ShowIcon = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(10, 23, 41);
            using (var g = CreateGraphics())
            {
                var scale = g.DpiX / 96d;
                var screen = Screen.FromControl(this).WorkingArea;
                MinimumSize = new Size((int)(604*scale), (int)(480*scale));
                ClientSize = new Size(Math.Min((int)(924*scale), screen.Width-50),
                                      Math.Min((int)(704*scale), screen.Height-65));
            }
            Shown += OpenPanel;
            FormClosing += (s, e) =>
            {
                if (modifying && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };
        }

        // Retain every history operation on systems without a working WebView2 runtime.
        private void UseNativeWindow()
        {
            if (IsDisposed || Disposing || chart != null) return;
            refresh.Stop();
            refresh.Tick -= CheckRevision;
            foreach (Control child in Controls.Cast<Control>().ToArray()) child.Dispose();
            chart = new ListeningChart();
            grid = new DataGridView();
            dates = new Label();
            status = new Label();
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            BackColor = Surface;
            ForeColor = Color.FromArgb(242, 247, 245);
            normal = new Font("Microsoft YaHei UI", 9.5f);
            heading = new Font(normal.FontFamily, 15, FontStyle.Bold);
            Font = normal;
            ClientSize = new Size(844, 650);
            MinimumSize = new Size(740, 568);
            var label = new Label { Text = "听歌统计", Font = heading, AutoSize = true, Location = new Point(22, 17) };
            Controls.Add(label);
            record = Command("", 436, 15, 108, ChangeRecording);
            import = Command("导入 Spotify 历史…", 554, 15, 166, Import);
            clear = Command("清空…", 730, 15, 90, ClearHistory);
            foreach (var b in new[] { record, import, clear }) b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            periods = Options(new[] { "今天", "近 7 天", "近 30 天", "今年", "全部" }, 64, 80, index =>
            {
                period = index;
                Recalculate();
            });
            dates.SetBounds(450, 64, 370, 34);
            dates.TextAlign = ContentAlignment.MiddleRight;
            dates.ForeColor = ListeningChart.Subtle;
            dates.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            chart.SetBounds(24, 119, 796, 205);
            chart.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
            tabs = Options(new[] { "歌曲榜", "艺人榜", "播放明细" }, 340, 92, index =>
            {
                tab = index;
                ShowRows(true);
            });
            status.SetBounds(24, 606, 796, 36);
            status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            status.ForeColor = ListeningChart.Subtle;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.AutoEllipsis = true;
            ConfigureTable();
            Controls.AddRange(new Control[] { chart, dates, grid, status });
            SetButtons();
            Reload(null);
            refresh.Start();
            refresh.Tick += (s, e) =>
            {
                if (busy || WindowState == FormWindowState.Minimized) return;
                if (revision != history.Revision || today != DateTime.Today) Reload(null);
            };
        }

        private Button Command(string text, int x, int y, int w, EventHandler click)
        {
            var button = new Button { Text = text, BackColor = ControlColor, ForeColor = ForeColor, FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand, UseVisualStyleBackColor = false, UseMnemonic = false };
            button.FlatAppearance.BorderSize = 0;
            button.SetBounds(x, y, w, 34);
            button.Click += click;
            Controls.Add(button);
            return button;
        }

        private Button[] Options(string[] labels, int y, int width, Action<int> select)
        {
            var buttons = new Button[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                buttons[i] = Command(labels[i], 24 + width * i, y, width - 3, (s, e) => select(index));
            }
            return buttons;
        }

        private void Highlight(Button[] group, int active)
        {
            for (int i = 0; i < group.Length; i++)
            {
                group[i].BackColor = i == active ? ListeningChart.Mint : ControlColor;
                group[i].ForeColor = i == active ? Surface : ForeColor;
                group[i].AccessibleDescription = i == active ? "当前选择" : "";
            }
        }

        private void SetButtons()
        {
            record.Text = recording ? "暂停记录" : "开始记录";
            record.ForeColor = ListeningChart.Mint;
            record.Enabled = !modifying;
            import.Enabled = clear.Enabled = !busy;
            Highlight(periods, period);
            Highlight(tabs, tab);
        }

        private void ChangeRecording(object sender, EventArgs e)
        {
            recording = !recording;
            toggle(recording);
            SetButtons();
            if (!busy) Reload(null);
        }

        private void ConfigureTable()
        {
            grid.AccessibleName = "听歌数据";
            grid.SetBounds(24, 387, 796, 215);
            grid.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom;
            grid.BackgroundColor = Surface;
            grid.BorderStyle = BorderStyle.None;
            grid.GridColor = ListeningChart.Line;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ReadOnly = grid.VirtualMode = true;
            grid.RowHeadersVisible = grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = grid.MultiSelect = grid.EnableHeadersVisualStyles = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.ScrollBars = ScrollBars.Vertical;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle {
                Font = Font, ForeColor = ListeningChart.Subtle, BackColor = ControlColor, Padding = new Padding(5, 0, 5, 0) };
            grid.DefaultCellStyle = new DataGridViewCellStyle { Font = Font, ForeColor = ForeColor, BackColor = Surface,
                SelectionBackColor = Color.FromArgb(46, 77, 69), SelectionForeColor = Color.White, Padding = new Padding(5, 0, 5, 0) };
            for (int i = 0; i < 5; i++)
            {
                var column = new DataGridViewTextBoxColumn { SortMode = DataGridViewColumnSortMode.NotSortable };
                column.DefaultCellStyle.Alignment = column.HeaderCell.Style.Alignment =
                    i < 3 ? DataGridViewContentAlignment.MiddleLeft : DataGridViewContentAlignment.MiddleRight;
                grid.Columns.Add(column);
            }
            grid.CellValueNeeded += CellValue;
        }

        private void CellValue(object sender, DataGridViewCellValueEventArgs e)
        {
            if (stats == null || e.RowIndex < 0) return;
            int i = e.RowIndex;
            if (tab == 2)
            {
                if (i >= stats.Plays.Count) return;
                var item = stats.Plays[i];
                switch (e.ColumnIndex)
                {
                    case 0: e.Value = item.EndUtc.ToLocalTime().ToString("yyyy.MM.dd  HH:mm"); break;
                    case 1: e.Value = item.Title; break;
                    case 2: e.Value = item.Artist; break;
                    case 3: e.Value = item.Id[0] == 'S' ? "Spotify" : "本机"; break;
                    case 4: e.Value = ListeningStats.Duration(item.Milliseconds); break;
                }
                return;
            }
            var list = tab == 0 ? stats.Songs : stats.Artists;
            if (i >= list.Count) return;
            var entry = list[i];
            switch (e.ColumnIndex)
            {
                case 0: e.Value = (i + 1).ToString("00"); break;
                case 1: e.Value = entry.Name; break;
                case 2: e.Value = entry.Detail; break;
                case 3: e.Value = entry.Count.ToString("N0"); break;
                case 4: e.Value = ListeningStats.Duration(entry.Milliseconds); break;
            }
        }

        private void ShowRows(bool reset)
        {
            Highlight(tabs, tab);
            if (stats == null) return;
            string[] labels = tab == 2 ? new[] { "结束时间", "歌曲", "艺人", "来源", "收听时长" } :
                new[] { "排名", tab == 0 ? "歌曲" : "艺人", tab == 0 ? "艺人" : "歌曲数", "播放次数", "累计时长" };
            float[] widths = tab == 2 ? new float[] { 23, 30, 19, 11, 17 } : new float[] { 9, 39, 22, 12, 18 };
            int first = reset ? 0 : Math.Max(0, grid.FirstDisplayedScrollingRowIndex);
            grid.SuspendLayout();
            grid.ColumnHeadersHeight = Math.Max(30, Font.Height + 12);
            grid.RowTemplate.Height = Math.Max(35, Font.Height + 16);
            for (int i = 0; i < labels.Length; i++)
            {
                grid.Columns[i].HeaderText = labels[i];
                grid.Columns[i].FillWeight = widths[i];
            }
            grid.RowCount = tab == 0 ? stats.Songs.Count : tab == 1 ? stats.Artists.Count : stats.Plays.Count;
            if (grid.RowCount > 0 && first < grid.RowCount) grid.FirstDisplayedScrollingRowIndex = first;
            grid.ClearSelection();
            grid.ResumeLayout();
            grid.Invalidate();
        }

        private void Recalculate(bool reset = true)
        {
            Highlight(periods, period);
            if (!modifying) UpdateStats(rows, reset, null);
        }

        private async void UpdateStats(List<ListenEntry> source, bool reset, string message)
        {
            int current = ++request;
            int range = Ranges[period];
            DateTime date = DateTime.Today;
            try
            {
                var result = await Task.Run(() => new ListeningStats(source, range, date));
                if (IsDisposed || current != request) return;
                stats = result;
                today = date;
                dates.Text = period == 4 && rows.Count == 0 ? "尚无记录" : result.Start.ToString("yyyy.MM.dd") +
                    (result.Start == result.End ? "" : "  —  " + result.End.ToString("yyyy.MM.dd"));
                chart.Display(result);
                Status(message);
                ShowRows(reset);
            }
            catch (Exception)
            {
                if (!IsDisposed && current == request) status.Text = "统计暂时不可用，请检查本地记录。";
            }
        }

        private void Status(string message)
        {
            status.Text = history.WriteError ?? message ?? (recording ?
                "正在记录  ·  仅保存在本机，按播放结束时的本地日期统计" :
                "记录已关闭  ·  可开始记录本机播放，或手动导入 Spotify 音乐播放历史。");
        }

        private async void Reload(string message)
        {
            if (busy || IsDisposed) return;
            busy = true;
            SetButtons();
            try
            {
                var read = history.ReadAsync();
                int snapshot = history.Revision;
                var data = await read;
                if (IsDisposed) return;
                rows = data;
                revision = snapshot;
                UpdateStats(data, false, message);
            }
            catch (Exception ex)
            {
                if (!IsDisposed) status.Text = ex is InvalidDataException ? ex.Message : "无法读取听歌记录，请检查存储目录。";
            }
            finally
            {
                busy = false;
                if (!IsDisposed) SetButtons();
            }
        }

        private string[] ChooseHistory()
        {
            using (var dialog = new OpenFileDialog { Filter = "Spotify 播放历史 (*.json)|*.json",
                Title = "选择已解压的 Spotify 音乐播放历史 JSON 文件（可多选）", Multiselect = true })
            {
                dialog.RestoreDirectory = true;
                return dialog.ShowDialog(this) == DialogResult.OK && !IsDisposed ? dialog.FileNames : null;
            }
        }

        private static string ImportNotice(int count)
        {
            return count == 0 ? "没有新增记录，请确认文件包含音乐播放历史。" :
                "已导入 " + count.ToString("N0") + " 条原始记录，统计中已合并匹配的重叠播放。";
        }

        private async void Import(object sender, EventArgs e)
        {
            var files = ChooseHistory();
            if (files != null) await ChangeHistory(files);
        }

        private bool ConfirmClear()
        {
            return MessageBox.Show(this, "将关闭记录并清空全部本机统计和已导入的历史。原始 Spotify 文件与歌词库会保留。此操作无法撤销。",
                "清空听歌统计？", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                == DialogResult.Yes && !IsDisposed;
        }

        private async void ClearHistory(object sender, EventArgs e)
        {
            if (!ConfirmClear()) return;
            if (recording) toggle(recording = false);
            await ChangeHistory(null);
        }

        private async Task ChangeHistory(string[] files)
        {
            busy = modifying = true;
            request++;
            SetButtons();
            status.Text = files == null ? "正在清空…" : "正在核对播放记录…";
            string message;
            try
            {
                if (files == null)
                {
                    await history.ClearAsync();
                    if (!IsDisposed) CloseReports();
                    message = "统计已清空，记录已关闭。";
                }
                else
                {
                    int count = await history.ImportAsync(files);
                    message = ImportNotice(count);
                }
                period = 4;
            }
            catch (Exception ex)
            {
                message = ex is InvalidDataException ? ex.Message : "操作未完成，请检查文件和目录权限。";
            }
            busy = modifying = false;
            if (!IsDisposed) Reload(message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                refresh.Dispose();
                if (heading != null) heading.Dispose();
                if (normal != null) normal.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
