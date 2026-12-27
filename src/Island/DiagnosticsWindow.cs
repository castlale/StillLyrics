using System;
using System.Drawing;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed class DiagnosticsWindow : NativeFrame
    {
        private readonly ListView rows = new ListView();
        private readonly Timer refresh = new Timer { Interval = 500 };

        internal DiagnosticsWindow(Func<string[]> snapshot)
        {
            SuspendLayout();
            Text = "歌词诊断 · 定格词岛";
            StartPosition = FormStartPosition.CenterScreen;
            ShowIcon = false;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(560, 436);
            MinimumSize = new Size(360, 256);
            PaddingChanged += (s, e) => FrameHeader(Padding.Top, BackColor, Padding.Top / 36.0, Text);
            Padding = new Padding(5, 36, 5, 5);
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            rows.Dock = DockStyle.Fill;
            rows.AccessibleName = "歌词诊断结果";
            rows.View = View.Details;
            rows.FullRowSelect = true;
            rows.ShowItemToolTips = true;
            rows.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            rows.Columns.Add("检查项");
            rows.Columns.Add("当前状态");
            Controls.Add(rows);
            foreach (string name in new[] { "歌曲", "播放来源", "Spotify 窗口", "最近读取", "当前歌词",
                "Spotify 歌词", "网易云", "LRCLIB", "AMLL", "自动重试", "显示器", "玻璃处理", "设置文件",
                "AMLL Hub 补查", "Unison 补查" })
                rows.Items.Add(name).SubItems.Add("");
            ResumeLayout();
            Action fit = () => rows.Columns[1].Width = Math.Max(rows.Font.Height * 8,
                rows.ClientSize.Width - rows.Columns[0].Width - 4);
            rows.Resize += (s, e) => fit();
            rows.ColumnWidthChanged += (s, e) => { if (e.ColumnIndex == 0) fit(); };
            Action update = () =>
            {
                string[] values = snapshot();
                for (int i = 0; i < values.Length; i++)
                {
                    var row = rows.Items[i];
                    if (row.SubItems[1].Text != values[i])
                    {
                        row.SubItems[1].Text = values[i];
                        row.ToolTipText = values[i];
                    }
                }
            };
            refresh.Tick += (s, e) => update();
            update();
            Shown += (s, e) =>
            {
                rows.AutoResizeColumn(0, ColumnHeaderAutoResizeStyle.ColumnContent);
                fit();
                refresh.Start();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) refresh.Dispose();
            base.Dispose(disposing);
        }
    }
}
