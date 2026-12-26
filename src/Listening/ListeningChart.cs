using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed class ListeningChart : Control
    {
        internal static readonly Color Mint = Color.FromArgb(153, 232, 196);
        internal static readonly Color Subtle = Color.FromArgb(177, 188, 189);
        internal static readonly Color Line = Color.FromArgb(55, 63, 66);
        private readonly ToolTip tip = new ToolTip { InitialDelay = 180, ReshowDelay = 30 };
        private ListeningStats stats;
        private int hover = -1;
        private Rectangle plot;

        internal ListeningChart()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleRole = AccessibleRole.Graphic;
        }

        internal void Display(ListeningStats value)
        {
            stats = value;
            hover = -1;
            tip.SetToolTip(this, null);
            AccessibleName = "收听时长 " + ListeningStats.Duration(value.Total) +
                "，播放 " + value.Plays.Count + " 次，歌曲 " + value.Songs.Count + " 首，艺人 " + value.Artists.Count + " 位";
            Invalidate();
        }

        private static void Print(Graphics g, string text, Font font, Color color, Rectangle area, bool right = false)
        {
            TextRenderer.DrawText(g, text, font, area, color, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                (right ? TextFormatFlags.Right : TextFormatFlags.Left));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (stats == null) return;
            var g = e.Graphics;
            float scale = Height / 205f;
            Func<int, int> px = n => (int)Math.Round(n * scale);
            int w = ClientSize.Width;
            int[] edges = { 0, w * 37 / 100, w * 54 / 100, w * 70 / 100, w * 86 / 100, w };
            string[] names = { "累计听歌", "播放次数", "歌曲", "艺人", "听歌天数" };
            string[] values = { ListeningStats.Duration(stats.Total), stats.Plays.Count.ToString("N0"),
                stats.Songs.Count.ToString("N0"), stats.Artists.Count.ToString("N0"), stats.Days.ToString("N0") };
            using (var large = new Font(Font.FontFamily, px(26), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var other = new Font(Font.FontFamily, px(22), FontStyle.Bold, GraphicsUnit.Pixel))
            {
                for (int i = 0; i < values.Length; i++)
                {
                    int width = edges[i + 1] - edges[i];
                    Print(g, names[i], Font, Subtle, new Rectangle(edges[i], 0, width, px(22)));
                    Print(g, values[i], i == 0 ? large : other, i == 0 ? Mint : ForeColor,
                        new Rectangle(edges[i], px(21), width, px(41)));
                }
            }
            plot = new Rectangle(0, px(96), w, px(78));
            if (stats.Plays.Count == 0)
            {
                Print(g, "这个时段还没有听歌记录", Font, Subtle, plot);
                return;
            }

            long max = stats.Values.Max();
            int peak = Array.IndexOf(stats.Values, max);
            int mark = hover >= 0 ? hover : peak;
            string caption = (hover < 0 ? "最高  " : "") + stats.Labels[mark] + "  ·  " + ListeningStats.Duration(stats.Values[mark]);
            Print(g, "按" + stats.Unit + "统计", Font, Subtle, new Rectangle(0, px(63), w / 2, px(25)));
            Print(g, caption, Font, Mint, new Rectangle(w / 4, px(63), 3 * w / 4, px(25)), true);
            using (var ink = new SolidBrush(Mint))
            using (var quiet = new SolidBrush(Color.FromArgb(88, 148, 132)))
            using (var guide = new Pen(Line))
            {
                g.DrawLine(guide, 0, plot.Top, w, plot.Top);
                g.DrawLine(guide, 0, plot.Bottom, w, plot.Bottom);
                float pitch = (float)w / stats.Values.Length;
                float width = Math.Max(1f, Math.Min(px(36), pitch * .7f));
                int step = Math.Max(1, (int)Math.Ceiling(px(83) / pitch));
                for (int i = 0; i < stats.Values.Length; i++)
                {
                    int h = (int)Math.Round(plot.Height * (double)stats.Values[i] / max);
                    float center = (i + .5f) * pitch;
                    if (stats.Values[i] > 0)
                        g.FillRectangle(i == mark ? ink : quiet, (int)(center - width / 2),
                            plot.Bottom - Math.Max(1, h), (int)width, Math.Max(1, h));
                    bool last = i == stats.Values.Length - 1;
                    if (!last && (i % step != 0 || stats.Values.Length - 1 - i < step)) continue;
                    int labelW = TextRenderer.MeasureText(g, stats.Labels[i], Font, Size.Empty, TextFormatFlags.NoPadding).Width + px(3);
                    int x = Math.Max(0, Math.Min(w - labelW, (int)center - labelW / 2));
                    Print(g, stats.Labels[i], Font, Subtle, new Rectangle(x, px(178), labelW, px(23)));
                }
            }
        }

        private void HoverIndex(int index)
        {
            if (hover == index) return;
            hover = index;
            tip.SetToolTip(this, index < 0 ? null : stats.Labels[index] + "  " + ListeningStats.Duration(stats.Values[index]));
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HoverIndex(stats != null && plot.Contains(e.Location) ? e.X * stats.Values.Length / plot.Width : -1);
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); HoverIndex(-1); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
