using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private sealed partial class FullscreenLyrics
        {
            private Bitmap artwork, paintedCover, sleeve, vinyl, paper, light;
            private bool highContrast;
            private Point lightOrigin;
            private double lastLight;
            private int MarginPx { get { return Math.Max(3, cover.Width / 12); } }

            private void ReleaseArtwork()
            {
                if (artwork != null) artwork.Dispose();
                if (sleeve != null) sleeve.Dispose();
                if (vinyl != null) vinyl.Dispose();
                if (paper != null) paper.Dispose();
                if (light != null) light.Dispose();
                artwork = sleeve = vinyl = paper = light = null;
                // Only the island owns the decoded album. The view keeps rendered pixels.
                paintedCover = null;
            }

            private bool UpdateBackdrop()
            {
                if (motion.Retracting && artwork != null) return false;
                if (paintedCover == (song == null ? null : island.coverImage) &&
                    highContrast == SystemInformation.HighContrast) return false;
                ReleaseArtwork();
                return true;
            }

            private void AdvanceArtwork(double now)
            {
                bool retracting = motion.Retracting;
                float previousExtension = motion.Extension;
                motion.Advance(now);
                UpdateTurntable();
                if (retracting && !motion.Retracting)
                {
                    ReleaseArtwork();
                    Invalidate();
                    return;
                }
                if (light != null && (now - lastLight >= 112 || !motion.Moving))
                {
                    lastLight = now;
                    Point origin = LightPosition();
                    if (lightOrigin != origin)
                    {
                        Invalidate(Rectangle.Union(new Rectangle(lightOrigin, light.Size), new Rectangle(origin, light.Size)));
                        lightOrigin = origin;
                    }
                }
                int side = cover.Width;
                if (previousExtension != motion.Extension)
                    Invalidate(new Rectangle(cover.Right - 2, cover.Top - MarginPx, side / 2 + MarginPx + 4, side + 2 * MarginPx));
                else
                    Invalidate(new Rectangle(cover.Right - 2, cover.Top + side / 4, side / 4 + 4, side / 2 + 4));
            }

            private void PaintArtwork()
            {
                paintedCover = song == null ? null : island.coverImage;
                highContrast = SystemInformation.HighContrast;
                artwork = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(artwork))
                {
                    g.Clear(highContrast ? Color.Black : BackColor);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    if (!highContrast) PaintWash(g);
                }
                if (song != null)
                {
                    Color accent = AlbumAccent(paintedCover);
                    if (!highContrast)
                    {
                        light = MakeLight(accent);
                        lightOrigin = LightPosition();
                    }
                    vinyl = MakeVinyl();
                    paper = MakeLabel(accent, song.Artist);
                }
                int margin = MarginPx;
                sleeve = new Bitmap(cover.Width + 2 * margin, cover.Height + 2 * margin, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(sleeve))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.TranslateTransform(margin, margin);
                    float side = cover.Width;
                    float radius = side * .018f;
                    for (int i = 1; i <= 20; i++)
                    {
                        float d = side * i / 410;
                        var state = g.Save();
                        g.TranslateTransform(-d, side * .026f - d);
                        using (var path = ReportStyle.Rounded(side + 2 * d, side + 2 * d, radius + d))
                        using (var shadow = new SolidBrush(Color.FromArgb(15 - i * 14 / 20, Color.Black)))
                            g.FillPath(shadow, path);
                        g.Restore(state);
                    }
                    using (var shape = ReportStyle.Rounded(side, side, radius))
                    {
                        var state = g.Save();
                        g.SetClip(shape);
                        if (paintedCover != null)
                            g.DrawImage(paintedCover, new Rectangle(0, 0, cover.Width, cover.Height));
                        else PaintEmptySleeve(g, side);
                        g.Restore(state);
                        using (var spine = new LinearGradientBrush(new RectangleF(0, 0, side * .026f, side),
                            Color.FromArgb(23, Color.White), Color.FromArgb(58, Color.Black), 0f))
                            g.FillRectangle(spine, 0, radius, side * .026f, side - 2 * radius);
                        using (var rim = new Pen(Color.FromArgb(54, Color.White), Math.Max(1, unit)))
                            g.DrawPath(rim, shape);
                    }
                }
            }

            private static Color AlbumAccent(Bitmap image)
            {
                if (image == null) return Color.FromArgb(146, 218, 202);
                Color best = Color.Black;
                int score = -1;
                using (var sample = new Bitmap(image, 24, 24))
                    for (int y = 0; y < 24; y++)
                    for (int x = 0; x < 24; x++)
                    {
                        Color c = sample.GetPixel(x, y);
                        int high = Math.Max(c.R, Math.Max(c.G, c.B));
                        int low = Math.Min(c.R, Math.Min(c.G, c.B));
                        int value = 2 * high - low;
                        if (value <= score) continue;
                        score = value;
                        best = c;
                    }
                float gain = 194f / Math.Max(64, (int)Math.Max(best.R, Math.Max(best.G, best.B)));
                return Color.FromArgb(53 + (int)(gain * best.R), 53 + (int)(gain * best.G), 53 + (int)(gain * best.B));
            }

            // The dark base stays put. Only a soft pool of light around the sleeve drifts,
            // leaving the transport controls and the reading column at a stable contrast.
            private Bitmap MakeLight(Color accent)
            {
                int s = cover.Width;
                var result = new Bitmap(footer.Left == cover.Left ? s * 2 : s * 3 / 2, s * 3 / 2, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(result))
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(0, 0, result.Width, result.Height);
                    using (var brush = new PathGradientBrush(path))
                    {
                        brush.InterpolationColors = new ColorBlend {
                            Positions = new[] { 0f, .22f, .67f, 1f },
                            Colors = new[] { Color.FromArgb(0, accent), Color.FromArgb(5, accent),
                                Color.FromArgb(35, accent), Color.FromArgb(49, accent) } };
                        g.FillPath(brush, path);
                    }
                }
                return result;
            }

            private Point LightPosition()
            {
                double phase = motion.Travel * Math.PI * 2;
                double center = footer.Left == cover.Left ? 1.03 : .6;
                return new Point(cover.Left + (int)Math.Round(cover.Width * (center + .245 * Math.Sin(phase / 23000))) - light.Width / 2,
                    cover.Top + (int)Math.Round(cover.Height * (.39 - .154 * Math.Cos(phase / 17500))) - light.Height / 2);
            }

            // Reduce the sleeve to broad fields of colour before enlarging it. Keep the lyric side dark
            // even for a white sleeve. The result is cached until the cover or the monitor changes.
            private void PaintWash(Graphics g)
            {
                using (var sample = new Bitmap(5, 5))
                using (var wrap = new ImageAttributes())
                {
                    if (paintedCover != null)
                    {
                        using (var small = Graphics.FromImage(sample))
                        {
                            small.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            small.DrawImage(paintedCover, new Rectangle(0, 0, 5, 5));
                        }
                        for (int y = 0; y < 5; y++)
                        for (int x = 0; x < 5; x++)
                        {
                            var c = sample.GetPixel(x, y);
                            double gain = Math.Min(.72 - x * .055 - y * .03,
                                (105.0 - 7 * x) / Math.Max(1, (int)Math.Max(c.R, Math.Max(c.G, c.B))));
                            sample.SetPixel(x, y, Color.FromArgb(9 + (int)(gain * c.R),
                                12 + (int)(gain * c.G), 19 + (int)(gain * c.B)));
                        }
                    }
                    else
                    {
                        using (var small = Graphics.FromImage(sample)) small.Clear(Color.FromArgb(21, 35, 52));
                        sample.SetPixel(0, 0, Color.FromArgb(53, 107, 121));
                        sample.SetPixel(1, 1, Color.FromArgb(69, 93, 119));
                        sample.SetPixel(0, 4, Color.FromArgb(104, 76, 80));
                        sample.SetPixel(4, 0, Color.FromArgb(55, 52, 85));
                    }
                    wrap.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(sample, ClientRectangle, 0, 0, 5, 5, GraphicsUnit.Pixel, wrap);
                }
                using (var shade = new LinearGradientBrush(ClientRectangle,
                    Color.FromArgb(6, 5, 7, 13), Color.FromArgb(128, 5, 7, 13), 78f))
                    g.FillRectangle(shade, ClientRectangle);
            }

            private static void PaintEmptySleeve(Graphics g, float side)
            {
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, side, side),
                    Color.FromArgb(68, 115, 137), Color.FromArgb(12, 23, 46), 75))
                    g.FillRectangle(b, 0, 0, side, side);
                using (var moon = new SolidBrush(Color.FromArgb(253, 200, 154)))
                    g.FillEllipse(moon, side * .27f, side * .22f, side * .17f, side * .17f);
                using (var wave = new Pen(Color.FromArgb(136, 152, 209, 201), side / 420))
                    for (int i = 0; i < 38; i++)
                    {
                        float y = side * (.51f + i * .012f);
                        g.DrawBezier(wave, 0, y, side * .36f, y + side * (.31f - i * .012f),
                            side * .7f, y - side * (.38f - i * .013f), side, y - side * .055f);
                    }
            }

            // A turn normally changes only half the paper label. Limit blits to the
            // damage rectangle, even when the cached source spans a whole monitor.
            private static void Blit(Graphics g, Bitmap source, Point origin, Rectangle clip)
            {
                var area = Rectangle.Intersect(new Rectangle(origin, source.Size), clip);
                if (area.Width <= 0 || area.Height <= 0) return;
                g.DrawImage(source, area, area.Left - origin.X, area.Top - origin.Y,
                    area.Width, area.Height, GraphicsUnit.Pixel);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                if (unit <= 0 || ClientSize.IsEmpty) { base.OnPaintBackground(e); return; }
                if (artwork == null) PaintArtwork();
                var g = e.Graphics;
                var clip = e.ClipRectangle;
                Blit(g, artwork, Point.Empty, clip);
                if (light != null) Blit(g, light, lightOrigin, clip);
                if (vinyl != null) DrawVinyl(g, clip);
                Blit(g, sleeve, new Point(cover.Left - MarginPx, cover.Top - MarginPx), clip);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var clip = e.ClipRectangle;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                if (clip.IntersectsWith(footer)) DrawFooter(g);
                if (clip.IntersectsWith(verses)) DrawVerses(g);
            }

            private void DrawFooter(Graphics g)
            {
                using (var format = new StringFormat(StringFormatFlags.NoWrap) {
                    Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center })
                using (var title = new Font(island.View.Family, U(29), FontStyle.Bold, GraphicsUnit.Pixel))
                using (var artist = new Font(island.View.Family, U(19), FontStyle.Regular, GraphicsUnit.Pixel))
                using (var secondary = new SolidBrush(Color.FromArgb(174, Color.White)))
                {
                    g.DrawString(song == null ? "定格词岛" : song.Title, title, Brushes.White,
                        new Rectangle(footer.Left, footer.Top, footer.Width, U(38)), format);
                    g.DrawString(song == null ? "Spotify" : song.Artist, artist, secondary,
                        new Rectangle(footer.Left, footer.Top + U(39), footer.Width, U(28)), format);
                    if (song == null || duration <= 0) return;
                    int y = SeekY;
                    bool dragging = island.scrubTrack != null;
                    bool active = dragging || seekHover;
                    float head = footer.Left + footer.Width * Math.Min(1f, Math.Max(0f, (float)elapsed / duration));
                    using (var line = new Pen(Color.FromArgb(active ? 95 : 59, Color.White), U(active ? 5 : 3)) {
                        StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawLine(line, footer.Left, y, footer.Right, y);
                        line.Color = Color.FromArgb(active ? 255 : 214, Color.White);
                        g.DrawLine(line, footer.Left, y, head, y);
                        if (dragging)
                            using (var halo = new SolidBrush(Color.FromArgb(52, Color.White)))
                                g.FillEllipse(halo, head - U(12), y - U(12), 2 * U(12), 2 * U(12));
                        int r = U(active ? 7 : 4);
                        g.FillEllipse(Brushes.White, head - r, y - r, r * 2, r * 2);
                    }
                    using (var clock = new Font("Segoe UI", U(14), GraphicsUnit.Pixel))
                    {
                        var bar = new Rectangle(footer.Left, y + U(6), footer.Width, U(23));
                        if (dragging)
                        {
                            int half = U(duration >= 3600 ? 34 : 24);
                            int x = Math.Max(footer.Left + half, Math.Min((int)head, footer.Right - 3 * half));
                            format.Alignment = StringAlignment.Center;
                            g.DrawString(TimeLabel(elapsed), clock, Brushes.White,
                                new Rectangle(x - half, y + U(11), 2 * half, U(23)), format);
                        }
                        else g.DrawString(TimeLabel(elapsed), clock, secondary, bar, format);
                        format.Alignment = StringAlignment.Far;
                        g.DrawString(TimeLabel(duration), clock, secondary, bar, format);
                        if (seekErrorUntil != 0)
                        {
                            format.Alignment = StringAlignment.Center;
                            using (var note = new Font(island.View.Family, U(14), GraphicsUnit.Pixel))
                                g.DrawString("跳转未确认，已恢复进度", note, Brushes.White, bar, format);
                        }
                    }
                }
            }

            private sealed class ScreenButton : Button
            {
                private readonly int direction;

                internal ScreenButton(string name, int direction)
                {
                    this.direction = direction;
                    AccessibleName = name;
                    Cursor = Cursors.Hand;
                    FlatStyle = FlatStyle.Flat;
                    BackColor = Color.Transparent;
                    SetStyle(ControlStyles.Opaque, false);
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    var view = Parent as FullscreenLyrics;
                    if (view == null) return;
                    var g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TranslateTransform(Width / 2f, Height / 2f);
                    g.ScaleTransform(Width / 48f, Height / 48f);
                    if (direction == 0)
                        using (var button = new SolidBrush(Color.FromArgb(35, Color.White)))
                            g.FillEllipse(button, -23, -23, 46, 46);
                    if (ClientRectangle.Contains(PointToClient(MousePosition)) || (Focused && ShowFocusCues))
                        using (var glow = new SolidBrush(Color.FromArgb(34, Color.White)))
                            g.FillEllipse(glow, -23, -23, 46, 46);
                    if (direction == 2)
                    {
                        using (var pen = new Pen(Color.FromArgb(205, Color.White), 2.2f) {
                            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            for (int i = 0; i < 4; i++)
                            {
                                g.DrawLines(pen, new[] { new Point(4, 11), new Point(4, 4), new Point(11, 4) });
                                g.RotateTransform(90);
                            }
                    }
                    else if (direction != 0)
                    {
                        g.ScaleTransform(direction, 1);
                        g.FillPolygon(Brushes.White, new[] { new Point(-9, -10), new Point(7, 0), new Point(-9, 10) });
                        g.FillRectangle(Brushes.White, 6, -10, 3, 20);
                    }
                    else if (view.playing)
                    {
                        g.FillRectangle(Brushes.White, -10, -12, 7, 24);
                        g.FillRectangle(Brushes.White, 3, -12, 7, 24);
                    }
                    else g.FillPolygon(Brushes.White, new[] { new Point(-8, -13), new Point(13, 0), new Point(-8, 13) });
                }
            }
        }
    }
}
