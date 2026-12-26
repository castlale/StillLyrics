using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed class VersionPicker : Form
    {
        private readonly TextBox query = new TextBox();
        private readonly ListBox versions = new ListBox();
        private readonly Button select = new Button();
        private readonly Label status = new Label();
        private readonly Playback item;
        private readonly bool words, translation;
        private CancellationTokenSource search;
        public Edition Selection { get; private set; }

        internal VersionPicker(Playback item, bool words, bool translation)
        {
            this.item = item;
            this.words = words;
            this.translation = translation;
            Text = "选择歌词版本 · " + item.Title;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9);
            ClientSize = new Size(580, 315);
            MinimumSize = new Size(460, 300);
            TopMost = true;
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12),
                ColumnCount = 2,
                RowCount = 5
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            foreach (int height in new[]
            {
                28,
                34,
                0,
                30,
                36
            }

            )
                panel.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
            var label = new Label
            {
                Text = "输入曲名、别名，或粘贴 Spotify 曲目链接、URI 或 ID",
                Dock = DockStyle.Fill
            };
            panel.Controls.Add(label, 0, 0);
            panel.SetColumnSpan(label, 2);
            query.Dock = DockStyle.Fill;
            query.Text = item.Title;
            query.AccessibleName = label.Text;
            panel.Controls.Add(query, 0, 1);
            var find = new Button
            {
                Text = "查询歌词",
                Dock = DockStyle.Fill
            };
            panel.Controls.Add(find, 1, 1);
            versions.Dock = DockStyle.Fill;
            versions.HorizontalScrollbar = true;
            versions.AccessibleName = "候选歌词版本";
            panel.Controls.Add(versions, 0, 2);
            panel.SetColumnSpan(versions, 2);
            status.Dock = DockStyle.Fill;
            status.AutoEllipsis = true;
            panel.Controls.Add(status, 0, 3);
            panel.SetColumnSpan(status, 2);
            select.Text = "记住此版本";
            select.Dock = DockStyle.Fill;
            select.Enabled = false;
            panel.Controls.Add(select, 1, 4);
            var cancel = new Button
            {
                Text = "取消",
                Dock = DockStyle.Right,
                DialogResult = DialogResult.Cancel
            };
            panel.Controls.Add(cancel, 0, 4);
            Controls.Add(panel);
            CancelButton = cancel;
            AcceptButton = select;
            ActiveControl = query;
            find.Click += (s, e) => Search();
            query.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    Search();
                }
            };
            versions.SelectedIndexChanged += (s, e) => select.Enabled = versions.SelectedItem != null;
            versions.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    Accept();
                }
            };
            select.Click += (s, e) => Accept();
            versions.DoubleClick += (s, e) => Accept();
            Shown += (s, e) => Search();
            FormClosed += (s, e) =>
            {
                if (search != null)
                    search.Cancel();
            };
        }

        private sealed class Row
        {
            internal Edition Entry;
            public override string ToString()
            {
                var lyric = Entry.Decode();
                string length = Entry.Source == Catalog.HubSource ? "时长未知" : Entry.Source == Catalog.UnisonSource ?
                    "按时长检索" : TimeSpan.FromSeconds(Entry.Duration).ToString(@"m\:ss");
                return string.Format("{0}  ·  {1} / {2}  ·  {3}  ·  {4}{5}{6}", Entry.Source, Entry.Title, Entry.Artist, length, Entry.Album, lyric.HasWords ? "  ·  逐字" : "", lyric.HasTranslation ? "  ·  译文" : "");
            }
        }

        private async void Search()
        {
            if (search != null)
                search.Cancel();
            string title = query.Text.Trim();
            versions.Items.Clear();
            select.Enabled = false;
            if (title.Length == 0)
            {
                status.Text = "请输入要查找的曲名。";
                return;
            }

            var id = SpotifyTrackId.Parse(title);
            if (id == null && (title.Contains("://") || title.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase)))
            {
                status.Text = "请粘贴完整的 Spotify 曲目链接或曲目 ID。";
                return;
            }
            var task = new CancellationTokenSource();
            search = task;
            status.Text = id == null ? "正在查询歌词…" : "正在按 Spotify 曲目 ID 查询逐字歌词…";
            try
            {
                CatalogResult result;
                if (id == null) result = await Catalog.Find(item, title, true, words, translation, task.Token);
                else
                {
                    var direct = await Catalog.SpotifyWords(item, id, task.Token);
                    if (task.IsCancellationRequested || IsDisposed) return;
                    if (direct == null)
                    {
                        status.Text = "没有可用的逐字版本。请核对当前歌曲、排除记录，或改用曲名查询。";
                        return;
                    }
                    result = new CatalogResult();
                    result.Items.Add(direct);
                }
                if (task.IsCancellationRequested || IsDisposed)
                    return;
                versions.Items.AddRange(result.Items.Select(x => (object)new Row { Entry = x }).ToArray());
                if (versions.Items.Count > 0)
                    versions.SelectedIndex = 0;
                status.Text = string.Format("播放器时长 {0:m\\:ss}   ·   {1} 个候选{2}", TimeSpan.FromSeconds(item.Duration), versions.Items.Count, result.Failures > 0 ? "   ·   部分词库暂不可用" : "");
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !task.IsCancellationRequested)
                    status.Text = id == null ? ex.Message : "按曲目 ID 查询暂不可用，请稍后重试。";
            }
            finally
            {
                if (search == task)
                    search = null;
                task.Dispose();
            }
        }

        private void Accept()
        {
            var row = versions.SelectedItem as Row;
            if (row != null)
            {
                Selection = row.Entry;
                DialogResult = DialogResult.OK;
            }
        }
    }
}
