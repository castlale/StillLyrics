using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private sealed partial class FullscreenLyrics
        {
            // The grooves are concentric. Their reflections stay aligned with the light
            // while only the paper label needs resampling on each revolution.
            private Bitmap MakeVinyl()
            {
                int side = cover.Width, size = side + 2 * MarginPx;
                var result = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(result))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TranslateTransform(size / 2f, size / 2f);
                    float radius = side * .484f;
                    for (int i = 18; i > 0; i--)
                    {
                        float r = radius + i * side * .003f;
                        using (var shadow = new SolidBrush(Color.FromArgb(12 - i * 10 / 18, Color.Black)))
                            g.FillEllipse(shadow, -r, -r + side * .025f, 2 * r, 2 * r);
                    }
                    var edge = new PointF[180];
                    var shades = new Color[edge.Length];
                    for (int i = 0; i < edge.Length; i++)
                    {
                        double a = i * 2 * Math.PI / edge.Length;
                        edge[i] = new PointF(radius * (float)Math.Cos(a), radius * (float)Math.Sin(a));
                        int value = 12 + (int)(52 * Math.Pow(Math.Cos(a + .77), 26) +
                            61 * Math.Pow(Math.Cos(a - .67), 22));
                        shades[i] = Color.FromArgb(value, value + 1, value + 5);
                    }
                    using (var surface = new PathGradientBrush(edge))
                    {
                        surface.CenterColor = Color.FromArgb(10, 10, 14);
                        surface.SurroundColors = shades;
                        g.FillEllipse(surface, -radius, -radius, 2 * radius, 2 * radius);
                    }
                    using (var groove = new Pen(Color.Black, Math.Max(.8f, side / 370f)))
                    {
                        for (int i = 0; i < 38; i++)
                        {
                            float r = radius * (.46f + .0135f * i);
                            groove.Color = Color.FromArgb(i % 8 == 0 ? 138 : 80, Color.Black);
                            g.DrawEllipse(groove, -r, -r, 2 * r, 2 * r);
                            r += radius * .006f;
                            groove.Color = Color.FromArgb(i % 8 == 0 ? 30 : 14, Color.White);
                            g.DrawEllipse(groove, -r, -r, 2 * r, 2 * r);
                        }
                        groove.Color = Color.FromArgb(195, Color.Black);
                        float rim = radius - groove.Width * 1.6f;
                        g.DrawEllipse(groove, -rim, -rim, 2 * rim, 2 * rim);
                        groove.Color = Color.FromArgb(92, Color.White);
                        g.DrawEllipse(groove, -radius, -radius, 2 * radius, 2 * radius);
                    }
                }
                return result;
            }

            private Bitmap MakeLabel(Color tint, string artist)
            {
                int d = Math.Max(12, (int)Math.Round(cover.Width * .42));
                var result = new Bitmap(d, d, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(result))
                using (var fill = new LinearGradientBrush(new Rectangle(0, 0, d, d), tint,
                    Color.FromArgb(tint.R * 9 / 10, tint.G * 9 / 10, tint.B * 9 / 10), 108f))
                using (var ink = new SolidBrush(Color.FromArgb(227, 22, 17, 18)))
                using (var rule = new Pen(Color.FromArgb(145, 32, 26, 21), Math.Max(.7f, d / 155f)))
                using (var font = new Font(island.View.Family, d * .101f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var imprint = new Font("Segoe UI", d * .068f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var format = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.FillEllipse(fill, 1, 1, d - 2, d - 2);
                    g.DrawEllipse(rule, d * .054f, d * .054f, d * .892f, d * .892f);
                    g.DrawString(artist ?? "", font, ink, new RectangleF(.16f * d, .2f * d, .68f * d, .18f * d), format);
                    g.DrawString("STILL LYRICS", imprint, ink, new RectangleF(.2f * d, .71f * d, .6f * d, .13f * d), format);
                    g.DrawLine(rule, d * .37f, d * .69f, d * .63f, d * .69f);
                    g.FillEllipse(ink, d * .452f, d * .452f, d * .096f, d * .096f);
                }
                return result;
            }

            private void DrawVinyl(Graphics g, Rectangle clip)
            {
                int side = cover.Width;
                int left = cover.Left + (int)Math.Round(side * motion.Extension) - MarginPx;
                int top = cover.Top - MarginPx;
                var area = new Rectangle(left, top, vinyl.Width, vinyl.Height);
                if (!clip.IntersectsWith(area) || clip.Right < cover.Right) return;
                Blit(g, vinyl, area.Location, clip);
                var state = g.Save();
                g.TranslateTransform(left + vinyl.Width / 2f, top + vinyl.Height / 2f);
                g.RotateTransform(motion.Angle);
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.DrawImage(paper, -paper.Width / 2f, -paper.Height / 2f, paper.Width, paper.Height);
                g.Restore(state);
            }
        }
    }
}
