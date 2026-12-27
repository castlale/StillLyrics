using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace StillLyrics
{
    // The interactive cover and the exported print share the same illustration and scales.
    internal sealed class ListeningChart : Control
    {
        private ListeningStats stats;
        private int peak, active, period;
        private bool pinned, hovering, recording, loaded;
        private Rectangle plot;
        private Bitmap backdrop, illustration;
        private float backdropScale;

        internal ListeningChart()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(11, 26, 49);
            ForeColor = Color.FromArgb(255, 244, 228);
            TabStop = false;
            AccessibleRole = AccessibleRole.Chart;
            AccessibleDescription = "移动鼠标或按方向键逐项查看时长，Home 或 End 跳到两端，Esc 回到峰值。";
        }

        internal bool Exploring { get { return hovering || pinned || Focused; } }
        private bool HasPlays { get { return stats != null && stats.Plays.Count > 0; } }

        internal void Display(ListeningStats value, int period = -1, bool recording = false)
        {
            loaded = true;
            this.period = period;
            this.recording = recording;
            stats = value;
            pinned = hovering = false;
            plot = Rectangle.Empty;
            TabStop = HasPlays;
            DiscardBackdrop();
            if (HasPlays)
            {
                peak = Array.IndexOf(stats.Values, stats.Values.Max());
                MoveTo(peak);
            }
            else AccessibleName = value == null ? "暂时无法读取记录" : "暂无听歌记录";
            Invalidate();
        }

        private void MoveTo(int index)
        {
            active = Math.Max(0, Math.Min(stats.Values.Length - 1, index));
            AccessibleName = "收听时长 " + ListeningStats.Duration(stats.Total) +
                "，播放 " + stats.Plays.Count + " 次，歌曲 " + stats.Songs.Count + " 首，艺人 " + stats.Artists.Count +
                " 位，听歌 " + stats.Days + " 天。" + stats.Labels[active] + "，" + ListeningStats.Duration(stats.Values[active]);
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            Invalidate();
        }

        internal static byte[] Landscape(ListeningStats value)
        {
            if (value == null || value.Plays.Count == 0) throw new InvalidOperationException("没有可导出的听歌记录。");
            const float w = 900, h = 360, edge = 37;
            int high = Array.IndexOf(value.Values, value.Values.Max());
            using (var image = new Bitmap(2160, 864, PixelFormat.Format32bppPArgb))
            using (var output = new MemoryStream())
            {
                using (var g = Graphics.FromImage(image))
                using (var source = Nightfall.Illustration())
                {
                    Nightfall.Prepare(g, 2.4f);
                    Nightfall.Scene(g, w, h, source, true);
                    Nightfall.Timeline(g, w, h, edge, value, high, high);
                    Nightfall.Print(g, w, edge, value);
                }
                image.Save(output, ImageFormat.Png);
                return output.ToArray();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            float scale = g.DpiX / 96f;
            float w = ClientSize.Width / scale, h = ClientSize.Height / scale;
            if (w < 90 || h < 80) return;
            float edge = w <= 660 ? 16 : w <= 760 ? 22 : Math.Min(72, Math.Max(22, w * .038f));
            // Hover changes only the moon marks and the histogram, not the large wallpaper or copy.
            if (backdrop == null || backdrop.Size != ClientSize || scale != backdropScale)
            {
                DiscardBackdrop();
                backdrop = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb);
                backdropScale = scale;
                using (var background = Graphics.FromImage(backdrop))
                {
                    Nightfall.Prepare(background, scale);
                    if (illustration == null) illustration = Nightfall.Illustration();
                    Nightfall.Scene(background, w, h, illustration, HasPlays);
                    Nightfall.Heading(background, w, h, edge, stats, period, recording, loaded);
                }
            }
            g.DrawImageUnscaled(backdrop, Point.Empty);
            if (!HasPlays) return;
            plot = Rectangle.Round(new RectangleF(edge * scale, .62f * ClientSize.Height,
                (w - 2 * edge) * scale, .35f * ClientSize.Height));
            var state = g.Save();
            Nightfall.Prepare(g, scale);
            Nightfall.Timeline(g, w, h, edge, stats, peak, active);
            g.Restore(state);
            if (Focused && ShowFocusCues)
            {
                using (var pen = new Pen(Nightfall.Gold, 2 * scale))
                    g.DrawRectangle(pen, Rectangle.Inflate(plot, (int)(6 * scale), (int)(6 * scale)));
            }
        }

        private void DiscardBackdrop()
        {
            if (backdrop != null) backdrop.Dispose();
            backdrop = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DiscardBackdrop();
                if (illustration != null) illustration.Dispose();
                illustration = null;
            }
            base.Dispose(disposing);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Right: case Keys.Up: case Keys.Left: case Keys.Down:
                case Keys.Home: case Keys.End: case Keys.Escape: return true;
                default: return base.IsInputKey(keyData);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!HasPlays) return;
            int next;
            switch (e.KeyData)
            {
                case Keys.Right: case Keys.Up: next = active + 1; break;
                case Keys.Left: case Keys.Down: next = active - 1; break;
                case Keys.Home: next = 0; break;
                case Keys.End: next = stats.Values.Length - 1; break;
                case Keys.Escape: next = peak; break;
                default: return;
            }
            e.SuppressKeyPress = true;
            pinned = e.KeyCode != Keys.Escape;
            MoveTo(next);
        }

        private int IndexAt(int x)
        {
            return (int)((long)(x - plot.Left) * stats.Values.Length / plot.Width);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            hovering = HasPlays && plot.Contains(e.Location);
            Cursor = hovering ? Cursors.Cross : Cursors.Default;
            if (!HasPlays || pinned) return;
            int next = hovering ? IndexAt(e.X) : peak;
            if (active != next) MoveTo(next);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!HasPlays || e.Button != MouseButtons.Left || !plot.Contains(e.Location)) return;
            Focus();
            int next = IndexAt(e.X);
            pinned = !pinned || active != next;
            MoveTo(next);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovering = false;
            if (HasPlays && !pinned) MoveTo(peak);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            pinned = false;
            if (HasPlays) MoveTo(peak);
        }
    }
}
