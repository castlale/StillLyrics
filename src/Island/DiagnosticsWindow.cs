using System;
using System.Drawing;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed class DiagnosticsWindow : Form
    {
        private readonly ListView rows = new ListView();
        private readonly Timer refresh = new Timer { Interval = 500 };

        internal DiagnosticsWindow(Func<string[]> snapshot)
        {
            Text = "歌词诊断 · 定格词岛";
            StartPosition = FormStartPosition.CenterScreen;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(470, 380);
            rows.Dock = DockStyle.Fill;
            rows.View = View.Details;
            rows.FullRowSelect = true;
            rows.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            rows.Columns.Add("检查项", 130);
            rows.Columns.Add("当前状态", 310);
            Controls.Add(rows);
            foreach (string name in new[] { "歌曲", "播放来源", "Spotify 窗口", "最近读取", "当前歌词",
                "Spotify 歌词", "网易云", "LRCLIB", "AMLL", "自动重试", "显示器", "玻璃处理", "设置文件",
                "AMLL Hub 补查", "Unison 补查" })
                rows.Items.Add(name).SubItems.Add("");
            rows.Resize += (s, e) => rows.Columns[1].Width = Math.Max(140, rows.ClientSize.Width - rows.Columns[0].Width - 4);
            Action update = () =>
            {
                string[] values = snapshot();
                for (int i = 0; i < values.Length; i++)
                {
                    var cell = rows.Items[i].SubItems[1];
                    if (cell.Text != values[i]) cell.Text = values[i];
                }
            };
            refresh.Tick += (s, e) => update();
            update();
            Shown += (s, e) => refresh.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) refresh.Dispose();
            base.Dispose(disposing);
        }
    }
}
