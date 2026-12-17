using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace StillLyrics
{
    // Geometry is constant while the desktop behind the island changes.
    internal sealed class CompactGlass : IDisposable
    {
        private struct LensPixel
        {
            public int Destination, X, Y, WeightX, WeightY, Mix;
            public double OffsetX, OffsetY;
        }

        private readonly LensPixel[] lens;
        private readonly int[] refracted, pixels;
        private readonly Rectangle source;
        private readonly Size captureSize;
        private readonly Bitmap material;
        private bool dirty = true;
        private Color lastCover;
        private int refraction = -1, lastTransmission = -1;
        private readonly Rectangle textArea;
        private int dark, light;
        internal Color Ink { get; private set; }
        internal Color WorstTextBackground { get; private set; }
        internal int Revision { get; private set; }
        internal Size OutputSize { get { return source.Size; } }
        internal void CopyMaterial(int[] output) { Array.Copy(pixels, output, pixels.Length); }

        internal CompactGlass(GraphicsPath outline, Rectangle source, Size captureSize, int band, Rectangle textArea)
        {
            this.source = source;
            this.captureSize = captureSize;
            this.textArea = textArea;
            material = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppRgb);
            pixels = new int[source.Width * source.Height];
            var map = new List<LensPixel>();
            using (var path = (GraphicsPath)outline.Clone())
            {
                path.Flatten(null, .25f);
                var points = path.PathPoints;
                for (int y = 0; y < source.Height; y++)
                for (int x = 0; x < source.Width; x++)
                {
                    if (Math.Min(x, source.Width - 1 - x) > source.Height + band) continue;
                    double closest = band * band, nx = 0, ny = 0;
                    for (int i = 0; i < points.Length; i++)
                    {
                        var a = points[i];
                        var b = points[(i + 1) % points.Length];
                        double dx = b.X - a.X, dy = b.Y - a.Y;
                        if (Math.Abs(dy) < .01) continue; // Only the two curved sides act as lenses.
                        double u = Math.Max(0, Math.Min(1, ((x + .5 - a.X) * dx + (y + .5 - a.Y) * dy) / (dx * dx + dy * dy)));
                        double ex = a.X + u * dx - x - .5, ey = a.Y + u * dy - y - .5;
                        double distance = ex * ex + ey * ey;
                        if (distance >= closest) continue;
                        closest = distance;
                        double len = Math.Sqrt(dx * dx + dy * dy);
                        double sign = (x < source.Width / 2) == (dy > 0) ? -1 : 1;
                        nx = sign * dy / len;
                        ny = -sign * dx / len;
                    }
                    double t = 1 - Math.Sqrt(closest) / band;
                    if (t <= 0) continue;
                    double offset = band * .48 * t * t * (3 - 2 * t);
                    map.Add(new LensPixel { Destination = y * source.Width + x, OffsetX = nx * offset, OffsetY = ny * offset,
                        Mix = (int)(255 * Math.Min(1, t * 2)) });
                }
            }
            lens = map.ToArray();
            refracted = new int[lens.Length];
        }

        internal void SetRefraction(int strength)
        {
            if (refraction == strength) return;
            refraction = strength;
            dirty = true;
            for (int i = 0; i < lens.Length; i++)
            {
                var p = lens[i];
                double sx = source.X + p.Destination % source.Width + p.OffsetX * strength / 50;
                double sy = source.Y + p.Destination / source.Width + p.OffsetY * strength / 50;
                sx = Math.Max(0, Math.Min(captureSize.Width - 1.001, sx));
                sy = Math.Max(0, Math.Min(captureSize.Height - 1.001, sy));
                p.X = (int)sx; p.WeightX = (int)((sx - p.X) * 256);
                p.Y = (int)sy; p.WeightY = (int)((sy - p.Y) * 256);
                lens[i] = p;
            }
        }

        // Interpolate each channel independently with eight-bit weights.
        private static int Blend(int a, int b, int weight)
        {
            int inv = 256 - weight;
            return (int)((((uint)(a & 0xff00ff) * (uint)inv + (uint)(b & 0xff00ff) * (uint)weight) >> 8) & 0xff00ff) |
                ((((a & 0xff00) * inv + (b & 0xff00) * weight) >> 8) & 0xff00);
        }

        internal bool Sample(IntPtr input, int stride)
        {
            bool changed = false;
            for (int i = 0; i < lens.Length; i++)
            {
                var p = lens[i];
                int at = p.Y * stride + 4 * p.X;
                int top = Blend(Marshal.ReadInt32(input, at), Marshal.ReadInt32(input, at + 4), p.WeightX);
                int bottom = Blend(Marshal.ReadInt32(input, at + stride), Marshal.ReadInt32(input, at + stride + 4), p.WeightX);
                int color = Blend(top, bottom, p.WeightY);
                if (color != refracted[i]) { refracted[i] = color; changed = true; }
            }
            return changed;
        }

        internal void UpdateBlur(byte[] bgra, Size size)
        {
            dirty = true;
            float sx = size.Width / (float)captureSize.Width, sy = size.Height / (float)captureSize.Height;
            int x0 = Math.Max(0, (int)((textArea.Left + source.X) * sx) - 1);
            int x1 = Math.Min(size.Width, (int)((textArea.Right + source.X) * sx) + 2);
            int y0 = Math.Max(0, (int)((textArea.Top + source.Y) * sy) - 1);
            int y1 = Math.Min(size.Height, (int)((textArea.Bottom + source.Y) * sy) + 2);
            int minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0;
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int i = 4 * (y * size.Width + x);
                minR = Math.Min(minR, bgra[i+2]); minG = Math.Min(minG, bgra[i+1]); minB = Math.Min(minB, bgra[i]);
                maxR = Math.Max(maxR, bgra[i+2]); maxG = Math.Max(maxG, bgra[i+1]); maxB = Math.Max(maxB, bgra[i]);
            }
            dark = Color.FromArgb(minR, minG, minB).ToArgb();
            light = Color.FromArgb(maxR, maxG, maxB).ToArgb();
        }

        internal void Render(Bitmap blur, Color cover, int transmission)
        {
            if (!dirty && lastCover == cover && lastTransmission == transmission) return;
            dirty = false;
            lastCover = cover;
            lastTransmission = transmission;
            float scaleX = blur.Width / (float)captureSize.Width, scaleY = blur.Height / (float)captureSize.Height;
            using (var g = Graphics.FromImage(material))
            using (var edges = new ImageAttributes())
            {
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = InterpolationMode.Bilinear;
                edges.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(blur, new Rectangle(Point.Empty, source.Size), source.X * scaleX, source.Y * scaleY,
                    source.Width * scaleX, source.Height * scaleY, GraphicsUnit.Pixel, edges);
            }
            var data = material.LockBits(new Rectangle(Point.Empty, source.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
            try
            {
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                for (int i = 0; i < lens.Length; i++)
                {
                    int index = lens[i].Destination;
                    pixels[index] = Blend(pixels[index], refracted[i], lens[i].Mix);
                }
                int tint = cover.ToArgb(), weight = 134;
                for (int attempt = 0; ; attempt++)
                {
                    var low = Color.FromArgb(Blend(dark, tint, weight) | unchecked((int)0xff000000));
                    var high = Color.FromArgb(Blend(light, tint, weight) | unchecked((int)0xff000000));
                    double black = (CoverColors.Luminance(low) + .05) / .05, white = 1.05 / (CoverColors.Luminance(high) + .05);
                    if (Math.Max(black, white) >= 4.5 || attempt == 24)
                    {
                        break;
                    }
                    if (weight < 198) weight += 8;
                    else tint = Blend(tint, CoverColors.Ink(cover) == Color.Black ? 0xffffff : 0, 36);
                }
                // 48 is the original adaptive tint. Both endpoints remain reachable on mixed backgrounds.
                if (transmission < 48)
                {
                    tint = Blend(cover.ToArgb(), tint, transmission * 256 / 48);
                    weight = 256 - (256 - weight) * transmission / 48;
                }
                else weight = weight * (100 - transmission) / 52;
                var darkest = Color.FromArgb(Blend(dark, tint, weight) | unchecked((int)0xff000000));
                var brightest = Color.FromArgb(Blend(light, tint, weight) | unchecked((int)0xff000000));
                double blackRatio = (CoverColors.Luminance(darkest) + .05) / .05;
                double whiteRatio = 1.05 / (CoverColors.Luminance(brightest) + .05);
                // The transmission slider can undo the original cover tint. Keep the
                // current ink on mixed backgrounds and correct the glass instead.
                if (Ink.IsEmpty || ((Ink == Color.Black ? blackRatio : whiteRatio) < 4.5 &&
                    Math.Max(blackRatio, whiteRatio) >= 4.5))
                    Ink = blackRatio >= whiteRatio ? Color.Black : Color.White;
                bool blackInk = Ink == Color.Black;
                WorstTextBackground = blackInk ? darkest : brightest;
                int target = blackInk ? 0xffffff : 0;
                int correction = 0;
                if ((blackInk ? blackRatio : whiteRatio) < 4.5)
                {
                    // Find the least 8-bit overlay that passes, using the same rounding as the pixels.
                    int worst = WorstTextBackground.ToArgb(), low = 0, high = 256;
                    while (high - low > 1)
                    {
                        int mid = (low + high) / 2;
                        Color adjusted = Color.FromArgb(Blend(worst, target, mid) | unchecked((int)0xff000000));
                        double level = CoverColors.Luminance(adjusted) + .05;
                        if ((blackInk ? level / .05 : 1.05 / level) >= 4.5) high = mid;
                        else low = mid;
                    }
                    correction = high;
                    WorstTextBackground = Color.FromArgb(Blend(worst, target, correction) | unchecked((int)0xff000000));
                }
                for (int i = 0; i < pixels.Length; i++)
                {
                    int color = Blend(pixels[i], tint, weight);
                    if (correction != 0) color = Blend(color, target, correction);
                    pixels[i] = color | unchecked((int)0xff000000);
                }
            }
            finally { material.UnlockBits(data); }
            Revision++;
        }

        public void Dispose() { material.Dispose(); }
    }
}
