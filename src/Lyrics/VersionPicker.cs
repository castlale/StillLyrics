using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed class VersionPicker : NativeFrame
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
            SuspendLayout();
            Text = "选择歌词版本 · " + item.Title;
            StartPosition = FormStartPosition.CenterScreen;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(640, 396);
            MinimumSize = new Size(460, 346);
            ShowIcon = false;
            TopMost = true;
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(7, 12, 7, 7),
                ColumnCount = 2,
                RowCount = 5
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < panel.RowCount; i++)
                panel.RowStyles.Add(i == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            var label = new Label
            {
                Text = "输入曲名、别名，或粘贴 Spotify 曲目链接、URI 或 ID",
                AutoSize = true,
                Margin = new Padding(3, 0, 3, 5),
                Dock = DockStyle.Fill
            };
            panel.Controls.Add(label, 0, 0);
            panel.SetColumnSpan(label, 2);
            query.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            query.Text = item.Title;
            query.AccessibleName = label.Text;
            query.TabIndex = 0;
            panel.Controls.Add(query, 0, 1);
            var find = new Button
            {
                Text = "查询歌词",
                TabIndex = 1,
                AutoSize = true,
                MinimumSize = new Size(90, 29),
                UseVisualStyleBackColor = true,
                Dock = DockStyle.Fill
            };
            panel.Controls.Add(find, 1, 1);
            versions.Dock = DockStyle.Fill;
            versions.TabIndex = 2;
            versions.IntegralHeight = false;
            versions.HorizontalScrollbar = true;
            versions.AccessibleName = "候选歌词版本";
            panel.Controls.Add(versions, 0, 2);
            panel.SetColumnSpan(versions, 2);
            status.Dock = DockStyle.Fill;
            status.Margin = new Padding(3, 5, 3, 5);
            status.MinimumSize = new Size(0, 21);
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.UseMnemonic = false;
            status.AutoEllipsis = true;
            panel.Controls.Add(status, 0, 3);
            panel.SetColumnSpan(status, 2);
            select.Text = "记住此版本";
            select.TabIndex = 3;
            select.AutoSize = true;
            select.MinimumSize = new Size(108, 30);
            select.UseVisualStyleBackColor = true;
            select.Anchor = AnchorStyles.Right;
            select.Enabled = false;
            panel.Controls.Add(select, 0, 4);
            var cancel = new Button
            {
                Text = "取消",
                TabIndex = 4,
                AutoSize = true,
                MinimumSize = new Size(90, 30),
                UseVisualStyleBackColor = true,
                Dock = DockStyle.Fill,
                DialogResult = DialogResult.Cancel
            };
            panel.Controls.Add(cancel, 1, 4);
            Controls.Add(panel);
            PaddingChanged += (s, e) => FrameHeader(Padding.Top, BackColor, Padding.Top / 36.0, Text);
            Padding = new Padding(5, 36, 5, 5);
            CancelButton = cancel;
            AcceptButton = find;
            ResumeLayout();
            ActiveControl = query;
            find.Click += (s, e) => Search();
            // Enter in the search box should never confirm a previous result.
            query.Enter += (s, e) => AcceptButton = find;
            query.Leave += (s, e) => AcceptButton = select;
            versions.SelectedIndexChanged += (s, e) => select.Enabled = versions.SelectedItem != null;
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
