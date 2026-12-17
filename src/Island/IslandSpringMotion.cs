#if !COMPACT_PREVIEW
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        // Keep the native window, the hit target and the desktop sample anchored to the same screen.
        private Region stationaryRegion;
        private int slidePixels;
        private bool SpringActive { get { return stationaryRegion != null; } }
        private Rectangle SpringBounds { get; set; }

        // The glass slides under the top edge. Only its overshoot stretches vertically.
        private Rectangle SpringMaterial
        {
            get
            {
                var box = SpringBounds;
                return new Rectangle(box.Left, Math.Min(0, box.Height - Height),
                    box.Width, Math.Max(Height, box.Height));
            }
        }

        private GraphicsPath SpringOutline()
        {
            var box = SpringMaterial;
            var outline = (GraphicsPath)glassOutline.Clone();
            using (var matrix = new Matrix((float)box.Width / Width, 0, 0, (float)box.Height / Height, box.X, box.Y))
                outline.Transform(matrix);
            return outline;
        }

        private void ApplySlide()
        {
            if (Region == null || glassOutline == null) return;
            if (revealDeadline == 0 && !spring.Hiding && !spring.Moving)
            {
                if (!SpringActive) return;
                ResetSlide();
            }
            else
            {
                var pose = spring.Pose;
                int width = (int)Math.Round(Width * pose.Span);
                int depth = revealDeadline != 0 ? 0 : (int)Math.Round(Height * pose.Depth);
                int travel = depth <= 0 ? Height : (int)Math.Round(Height * (1 - pose.Content));
                var visible = new Rectangle((Width - width) / 2, 0, width, depth);
                if (SpringActive && visible == SpringBounds && travel == slidePixels) return;
                if (!SpringActive)
                {
                    stationaryRegion = Region.Clone();
                    // A quick reversal may never reach the 80 ms desktop polling tick.
                    if (glassSampler != null && ActiveLens != null) glassSampler.Request(null, false);
                }
                SpringBounds = visible;
                slidePixels = travel;
                using (var path = SpringOutline())
                {
                    var displayed = new Region(path);
                    // Even the widened shoulders inside ClientRectangle belong to the transparent
                    // edge window. The interactive HWND may shrink but must never gain new hit pixels.
                    displayed.Intersect(stationaryRegion);
                    Region = displayed;
                }
            }
            // The controls, ink and timing marks translate without changing their size.
            previous.Top = nextSong.Top = transport.Top = -slidePixels;
            SyncEdge(true);
            if (!SpringActive && Visible && Opacity > 0 && ActiveLens != null)
            {
                // Refresh immediately with the restored outline and the latest cover colour.
                nextCapture = 0;
                UpdateBackdrop(clock.ElapsedMilliseconds);
            }
            Invalidate(true);
            OnFadeSample();
        }

        private void ResetSlide()
        {
            if (SpringActive)
            {
                Region = stationaryRegion;
                stationaryRegion = null;
            }
            SpringBounds = ClientRectangle;
            slidePixels = 0;
        }

        private void PaintSpringGlass(Graphics g, GlassFrameBuffer lens)
        {
            if (!SpringActive) { g.DrawImageUnscaled(lens.Surface, 0, 0); return; }
            using (var wrap = new ImageAttributes())
            {
                wrap.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(lens.Surface, SpringMaterial, 0, 0, Width, Height, GraphicsUnit.Pixel, wrap);
            }
        }

        private void PaintSpringOverflow(Graphics g)
        {
            // IslandEdge already excluded the stationary hit region and clipped to this monitor.
            using (var outline = SpringOutline())
                g.SetClip(outline, CombineMode.Intersect);
            using (var brush = new SolidBrush(BackColor)) g.FillRectangle(brush, SpringBounds);
            var lens = ActiveLens;
            if (lens != null) PaintSpringGlass(g, lens);
            // The time scale is the only foreground layer close enough to cross the lower edge.
            g.TranslateTransform(0, -slidePixels);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            PaintProgress(g);
            g.TranslateTransform(0, slidePixels);
            PaintTopShade(g, SpringBounds);
        }
    }
}
#endif
