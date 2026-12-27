using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using Snapshot = StillLyrics.ReportDescription.Snapshot;
using Track = StillLyrics.ReportDescription.Track;

namespace StillLyrics
{
    // One immutable selection per scene. The preview, print and movie share the same
    // ten-second clock and 1200 x 1920 coordinate space, including the closing frame.
    internal sealed class StoryScene : IDisposable
    {
        private const double Tau = 2 * Math.PI;
        private static readonly Color Cream = Color.FromArgb(255, 245, 226);
        private static readonly Color Mute = Color.FromArgb(195, 211, 225);
        private static readonly Point[] Stars = { new Point(95, 365), new Point(166, 203), new Point(761, 284),
            new Point(954, 190), new Point(1116, 402), new Point(1030, 350), new Point(111, 598) };
        private readonly Color navy, gold, tint;
        private readonly double[] hours;
        private readonly double share;
        private readonly bool showBar;
        private const int Sky = 0, Disc = 1, TitleLayer = 2, MetricLayer = 3, DetailLayer = 4, FootLayer = 5;
        private readonly Bitmap[] originals = new Bitmap[6];
        private Bitmap[] scaled;

        internal StoryScene(ReportDescription description, string choiceKey, bool names, bool dates)
        {
            var d = description.d;
            bool monthly = d.Kind == "month", quarterly = d.Kind == "quarter";
            navy = ReportInk.ColorOf(monthly ? "#211b37" : quarterly ? "#0a2734" : "#0a192f");
            gold = ReportInk.ColorOf(monthly ? "#ffc3a0" : quarterly ? "#ffcf8a" : "#ffcf8b");
            tint = ReportInk.ColorOf(monthly ? "#eb8d9e" : quarterly ? "#70d4bc" : "#82b9ea");
            double peak = Math.Max(1L, d.Hours.Max());
            hours = d.Hours.Select(h => h / peak).ToArray();

            int index;
            Track selected = choiceKey == "again" ? d.Reunion :
                int.TryParse(choiceKey, out index) && index >= 0 && index < d.Choices.Length ? d.Choices[index] : null;
            var song = selected ?? description.automatic;
            var tag = "播放次数最多" + song.Tied;
            string number = Count(song.Count), unit = "次", caption = "分布在 " + song.Days + " 个有记录的日子里";
            string legend = "这首歌占全部听歌时间";
            share = (double)song.Ms / d.TotalMs;
            Track other = null;
            if (selected != null)
            {
                if (choiceKey == "again")
                {
                    tag = "又听见这首歌";
                    number = Count(song.GapDays);
                    unit = "天";
                    caption = "两次记录之间的间隔";
                }
                else tag = "我选的代表曲";
            }
            else if (song == d.SharedTop)
            {
                tag = "每月都听的歌中，累计时长最长" + song.Tied;
                number = Count(d.SharedSongs);
                unit = "首";
                caption = "在有记录的 " + d.ActiveMonths + " 个月里，月月都在";
                share = (double)d.SharedMs / d.TotalMs;
                legend = "这些歌占全部听歌时间";
            }
            else if (quarterly && !song.Same(d.TopDays) && song.Days < d.TopDays.Days)
            {
                caption = "集中在 " + song.Days + " 天里";
                other = d.TopDays;
            }
            else if (monthly && song.Artist == d.TopArtist.Artist && d.TopArtist.Ties == 1)
            {
                if (song == d.ArtistTrack) tag = "本月艺人榜首 · 听得最久的一首" + song.Tied;
                share = (double)song.Ms / d.TopArtist.Ms;
                legend = "听这位艺人的时间，这首歌占了";
            }
            showBar = other == null;

            try
            {
                using (var photo = ReportInk.LoadNightfall())
                {
                    originals[Sky] = Layer(0, 1920, g => Backdrop(g, photo, d, monthly ? 28 : quarterly ? -24 : 0));
                    originals[Disc] = Vinyl(photo);
                }
                // Keep labels on separate transparent sheets: entry opacity and position
                // are animated, but glyph shaping never needs to run for every video frame.
                originals[TitleLayer] = Layer(850, 340, g => Title(g, song, tag, names));
                originals[MetricLayer] = Layer(1210, 300, g => Metric(g, song, number, unit, caption));
                originals[DetailLayer] = Layer(1450, 320, g => Detail(g, d, other, legend, names));
                originals[FootLayer] = Layer(1770, 150, g => Footer(g, d, dates));
            }
            catch { Dispose(); throw; }
        }

        private static string Count(int n) { return n.ToString("N0", CultureInfo.InvariantCulture); }
        private static string Short(string day) { return day.Substring(5).Replace('-', '.'); }
        private static string Duration(long ms)
        {
            long minutes = (ms / 1000 + 30) / 60;
            return minutes < 60000 ? ListeningStats.Duration(ms) :
                (minutes / 60).ToString("N0", CultureInfo.InvariantCulture) + " 小时 " + (minutes % 60).ToString("00") + " 分";
        }

        private static Bitmap Layer(int top, int height, Action<Graphics> draw)
        {
            var layer = new Bitmap(1200, height, PixelFormat.Format32bppPArgb);
            try
            {
                using (var g = Graphics.FromImage(layer))
                {
                    ReportInk.Setup(g);
                    g.TranslateTransform(0, -top);
                    draw(g);
                }
                return layer;
            }
            catch { layer.Dispose(); throw; }
        }

        private static void Circle(Graphics g, float x, float y, float r, Color color, float weight = 0)
        {
            if (weight > 0)
            {
                using (var pen = new Pen(color, weight)) g.DrawEllipse(pen, x - r, y - r, r * 2, r * 2);
            }
            else using (var ink = new SolidBrush(color)) g.FillEllipse(ink, x - r, y - r, r * 2, r * 2);
        }

        private static void Line(Graphics g, float x, float y, float x2, float y2, Color color, float width = 2)
        {
            using (var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(pen, x, y, x2, y2);
        }

        private static void Glow(Graphics g, float x, float y, float radius, Color color)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(x - radius, y - radius, radius * 2, radius * 2);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = color;
                    brush.SurroundColors = new[] { Color.FromArgb(0, color) };
                    g.FillPath(brush, path);
                }
            }
        }

        private static void Star(Graphics g, float x, float y, float r, Color color)
        {
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(color))
            {
                float w = r * .75f;
                // Quadratic arcs with the centre as their shared control point.
                path.AddBezier(x, y-r, x, y-r/3, x+w/3, y, x+w, y);
                path.AddBezier(x+w, y, x+w/3, y, x, y+r/3, x, y+r);
                path.AddBezier(x, y+r, x, y+r/3, x-w/3, y, x-w, y);
                path.AddBezier(x-w, y, x-w/3, y, x, y-r/3, x, y-r);
                g.FillPath(brush, path);
            }
        }

        private void Backdrop(Graphics g, Bitmap photo, Snapshot d, int hue)
        {
            g.Clear(navy);
            using (var attrs = ReportInk.Hue(hue))
                g.DrawImage(photo, new[] { new PointF(-1161, 246), new PointF(-1161 + 2172 * 1.13f, 246),
                    new PointF(-1161, 246 + 724 * 1.13f) }, new RectangleF(0, 0, photo.Width, photo.Height),
                    GraphicsUnit.Pixel, attrs);

            Color clear = Color.FromArgb(0, navy);
            using (var mask = new LinearGradientBrush(new Point(0, 230), new Point(0, 1050), navy, navy))
            {
                mask.InterpolationColors = new ColorBlend { Colors = new[] { navy, clear, clear, navy, navy },
                    Positions = new[] { 0f, .26f, .61f, .97f, 1f } };
                g.FillRectangle(mask, 0, 230, 1200, 838);
            }
            Glow(g, 427, 443, 397, Color.FromArgb(102, gold));
            Glow(g, 793, 490, 104, Color.FromArgb(127, 255, 209, 132));
            Glow(g, 1095, 1407, 690, Color.FromArgb(20, tint));
            uint seed = 19;
            Func<double> next = () => (seed = unchecked(1664525u * seed + 1013904223u)) / 4294967296d;
            for (int i = 0; i < 170; i++)
            {
                float x = (float)(next() * 1200), y = (float)(160 + next() * 424);
                if (y > 423 && x > 665) continue;
                Circle(g, x, y, (float)(.5 + next() * 1.85), i % 2 == 1 ? Color.FromArgb(119, Cream) : Color.FromArgb(153, gold));
            }
            using (var light = new SolidBrush(Color.FromArgb(9, 243, 236, 222)))
            using (var dark = new SolidBrush(Color.FromArgb(14, 0, 0, 0)))
                for (int i = 0; i < 70000; i++)
                    g.FillRectangle(i % 2 == 1 ? light : dark, (float)(next() * 1200), (float)(next() * 1920), 1.5f, 1.5f);

            int[] bars = { 11, 29, 43, 27, 15, 6 };
            for (int i = 0; i < bars.Length; i++)
                Line(g, 79 + i * 9, 88 - bars[i] / 2f, 79 + i * 9, 88 + bars[i] / 2f, gold, 5);
            ReportInk.Text(g, "StillLyrics", 144, 103, 49, Cream, "Georgia", 400, "left", 299, .78f, true);
            string period = d.Key.Substring(0, 4) + " 年";
            if (d.Kind == "quarter") period += " 第" + "一二三四"[d.Key[6] - '1'] + "季度   /   季报";
            else if (d.Kind == "month") period += " " + d.Key.Substring(5).TrimStart('0') + " 月   /   月报";
            else period += "   /   年报";
            Text(g, period, 1124, 100, 36, 636, Cream, "sans", 600, "right");
            Line(g, 78, 1206, 1122, 1206, Color.FromArgb(84, Cream));
        }

        private Bitmap Vinyl(Bitmap photo)
        {
            var disc = new Bitmap(560, 560, PixelFormat.Format32bppPArgb);
            try
            {
                // GDI+ has no angular gradient. Compute it once per scene, then rotate the
                // texture with the grooves and the clipped centre artwork as one surface.
                var shades = new[] { "#08131e", "#1b3248", "#668096", "#152c45", "#07111c", "#102036",
                    "#09101b", "#13283e", "#51667a", "#1f3a57", "#050d16", "#102236", "#08131e" }
                    .Select(ReportInk.ColorOf).ToArray();
                var pixels = new int[560 * 560];
                for (int y = 0; y < 560; y++)
                for (int x = 0; x < 560; x++)
                {
                    double dx = x - 279.5, dy = y - 279.5;
                    double r2 = dx * dx + dy * dy;
                    if (r2 > 260 * 260) continue;
                    int offset = y * 560 + x;
                    if (r2 > 256 * 256) { pixels[offset] = unchecked((int)0xff071019); continue; }
                    double pos = (Math.Atan2(dy, dx) + .36) * 12 / Tau;
                    if (pos < 0) pos += 12;
                    int step = (int)pos;
                    double fraction = pos - step;
                    Color a = shades[step], b = shades[step + 1];
                    pixels[offset] = Color.FromArgb((int)(a.R + (b.R-a.R)*fraction + .5),
                        (int)(a.G + (b.G-a.G)*fraction + .5), (int)(a.B + (b.B-a.B)*fraction + .5)).ToArgb();
                }
                var bits = disc.LockBits(new Rectangle(0, 0, 560, 560), ImageLockMode.WriteOnly, disc.PixelFormat);
                try { Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length); }
                finally { disc.UnlockBits(bits); }
                using (var g = Graphics.FromImage(disc))
                {
                    ReportInk.Setup(g);
                    g.TranslateTransform(280, 280);
                    Circle(g, 0, 0, 258, Color.FromArgb(221, gold), 2);
                    for (int r = 94; r < 253; r += 3)
                        Circle(g, 0, 0, r, r % 5 == 0 ? Color.FromArgb(9, 15, 31) : Color.FromArgb(66, Cream), 1.2f);
                    for (int r = 100; r < 250; r += 26) Circle(g, 0, 0, r, Color.FromArgb(119, 11, 20, 47), 4);
                    Circle(g, 0, 0, 93, Color.FromArgb(7, 22, 37));
                    Circle(g, 0, 0, 88, gold);
                    Circle(g, 0, 0, 81, Color.FromArgb(10, 33, 53));
                    var state = g.Save();
                    using (var mask = new GraphicsPath())
                    {
                        mask.AddEllipse(-77, -77, 154, 154);
                        g.SetClip(mask);
                        g.DrawImage(photo, new Rectangle(-78, -78, 156, 156), 1266, 16, 693, 693, GraphicsUnit.Pixel);
                    }
                    g.Restore(state);
                    Circle(g, 0, 0, 78, tint, 2);
                    Circle(g, 0, 0, 13, gold);
                    Circle(g, 0, 0, 7, Color.FromArgb(8, 21, 37));
                }
                return disc;
            }
            catch { disc.Dispose(); throw; }
        }

        private static float Text(Graphics g, string text, float x, float baseline, float size, float width, Color color,
            string family = "sans", int weight = 500, string align = "left", float minScale = .78f)
        {
            float measured = ReportInk.Measure(g, text, size, family, weight);
            if (measured > width)
                size = (float)Math.Max(Math.Floor(size * minScale), Math.Floor(size * width / measured));
            return ReportInk.Text(g, text, x, baseline, size, color, family, weight, align, width, 1);
        }

        private void Title(Graphics g, Track song, string tag, bool names)
        {
            Star(g, 95, 914, 18, gold);
            Text(g, tag, 132, 928, 37, 984, gold, "sans", 600);
            Text(g, names ? song.Title : "一首歌，一段时间", 71, 1054, 99, 1058, Cream, "serif", 700, "left", .61f);
            Text(g, names ? song.Artist : "已隐藏歌名与艺人", 78, 1134, 48, 660, gold);
            Text(g, Duration(song.Ms), 1120, 1134, 39, 365, Mute, "sans", 500, "right");
        }

        private void Metric(Graphics g, Track song, string number, string unit, string caption)
        {
            float width = Text(g, number, 66, 1426, 198, 437, gold, "Georgia", 400);
            Text(g, unit, 84 + width, 1413, 58, 82, gold, "serif", 600);
            float left = Math.Max(454, width + 205);
            Text(g, caption, left, 1355, 46, 1128 - left, Cream, "serif", 600);
            string second = unit == "次"
                ? "每个听过的日子，平均 " + ((double)song.Count / song.Days).ToString("F2", CultureInfo.InvariantCulture) + " 次"
                : "这首歌听了 " + Count(song.Count) + " 次，分布在 " + song.Days + " 天";
            Text(g, second, left, 1422, 34, 1128 - left, Mute);
        }

        private void Detail(Graphics g, Snapshot d, Track other, string legend, bool names)
        {
            if (other != null)
            {
                Text(g, "出现天数最多" + (other.Ties > 1 ? " · 并列之一" : ""), 78, 1550, 35, 590, tint, "sans", 600);
                Text(g, Count(other.Count) + " 次   /   " + other.Days + " 天", 1122, 1550, 42, 411, gold, "sans", 600, "right");
                Text(g, names ? other.Title : "另一首歌", 76, 1638, 56, 1045, Cream, "serif", 600);
                Text(g, names ? other.Artist : "累计 " + Duration(other.Ms), 78, 1704, 39, 1000, Mute);
                return;
            }
            Text(g, legend, 78, 1570, 40, 742, Cream);
            Text(g, (share * 100).ToString("F1", CultureInfo.InvariantCulture) + "%", 1124, 1574, 69, 302, tint, "Georgia", 500, "right");
            Line(g, 84, 1636, 1115, 1636, Color.FromArgb(56, Cream), 16);
            Text(g, "共 " + Count(d.SongCount) + " 首歌   ·   " + Count(d.Days) + " 天有音乐", 77, 1721, 35, 663, Mute);
            Text(g, Duration(d.TotalMs), 1122, 1721, 35, 381, Mute, "sans", 500, "right");
        }

        private void Footer(Graphics g, Snapshot d, bool dates)
        {
            Line(g, 78, 1787, 1122, 1787, Color.FromArgb(84, Cream));
            string range = Short(d.First) + (d.First == d.Last ? "" : " — " + Short(d.Last));
            string note = dates ? range + " 有记录" + (d.Ongoing ? "   ·   截至 " + Short(d.End) : "") +
                (d.Kind == "year" ? "   ·   共 " + d.ActiveMonths + " 个月" : "") :
                "依据本机记录   ·   " + (d.Kind == "month" ? d.Days + " 天" : d.ActiveMonths + " 个月") +
                "有记录" + (d.Ongoing ? "   ·   本期未结束" : "");
            Text(g, note, 78, 1864, 32, 918, Mute);
            Star(g, 1106, 1853, 16, gold);
        }

        private static float Ease(double x)
        {
            double remaining = 1 - Math.Max(0, Math.Min(1, x));
            return (float)(1 - remaining * remaining * remaining);
        }

        private static float Section(Graphics g, Bitmap layer, int y, double elapsed, float scale)
        {
            float u = Ease(elapsed / .96);
            if (u == 1) g.DrawImage(layer, 0, y, 1200f, layer.Height / scale);
            else if (u > 0)
            {
                using (var alpha = new ImageAttributes())
                {
                    alpha.SetColorMatrix(new ColorMatrix { Matrix33 = u });
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    float top = y + 28 * (1 - u);
                    g.DrawImage(layer, new[] { new PointF(0, top), new PointF(1200, top), new PointF(0, top + layer.Height / scale) },
                        new RectangleF(0, 0, layer.Width, layer.Height), GraphicsUnit.Pixel, alpha);
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                }
            }
            return u;
        }

        private void Harbour(Graphics g, double t)
        {
            double flash = .55 + .45 * Math.Cos(t * Tau / 5);
            var state = g.Save();
            g.TranslateTransform(794, 491);
            g.RotateTransform((float)((-.24 + .22 * Math.Sin(Tau * t / 5)) * 360 / Tau));
            var color = Color.FromArgb((int)(184 * (.45 + .5 * flash)), 255, 217, 147);
            using (var beam = new LinearGradientBrush(new Point(0, 0), new Point(455, 0), color, Color.FromArgb(0, color)))
            {
                beam.WrapMode = WrapMode.TileFlipX;
                g.FillPolygon(beam, new[] { new Point(0, -7), new Point(455, -92), new Point(455, 64), new Point(0, 6) });
            }
            g.Restore(state);
            Glow(g, 794, 491, (float)(44 + flash * 37), Color.FromArgb(170, 255, 202, 105));
            for (int i = 0; i < 24; i++)
            {
                float half = (8 + i * 31 % 68) / 2f;
                float x = (float)(427 + Math.Sin(i * 19) * 110 + Math.Sin(t * 1.3 + i) * 15);
                int y = 739 + i * 4;
                int alpha = (int)(255 * (1 - i / 25d) * (.28 + .19 * Math.Sin(i + t * 2.5)));
                Line(g, x - half, y, x + half, y, Color.FromArgb(alpha, gold), 2.7f);
            }
            for (int i = 0; i < Stars.Length; i++)
                Star(g, Stars[i].X, Stars[i].Y, (float)(8 + 5 * Math.Sin(1.9 * t + i * 4)), i % 2 == 1 ? gold : Cream);
        }

        private void Record(Graphics g, double t, Bitmap vinyl)
        {
            var state = g.Save();
            g.TranslateTransform(427, 454 + 38 * (1 - Ease(t / 1.45)));
            Circle(g, 0, 0, 294, Color.FromArgb(102, gold), 1.6f);
            for (int h = 0; h < hours.Length; h++)
            {
                double angle = (h - 6) * Tau / 24;
                float x = (float)Math.Cos(angle), y = (float)Math.Sin(angle);
                float end = 283 + (float)hours[h] * 29 * Ease((t - h * .045) / .85);
                Line(g, x * 270, y * 270, x * end, y * end, hours[h] > 0 ? gold : Color.FromArgb(101, gold),
                    hours[h] > 0 ? 5 : 2);
            }
            g.RotateTransform((float)(.12 * 360 / Tau + 36 * t));
            g.DrawImage(vinyl, -280, -280, 560, 560);
            g.Restore(state);
        }

        // Downsample the artwork once for a preview or movie. This also filters
        // grooves finer than a screen pixel before rotation to avoid moiré.
        private Bitmap[] Layers(float scale)
        {
            int width = Math.Max(1, (int)Math.Round(scale * 1200));
            if (width >= 1200) return originals;
            if (scaled != null && width == scaled[Sky].Width) return scaled;
            if (scaled != null) foreach (var part in scaled) part.Dispose();
            scaled = new Bitmap[originals.Length];
            try
            {
                using (var edge = new ImageAttributes())
                {
                    edge.SetWrapMode(WrapMode.TileFlipXY);
                    for (int i = 0; i < originals.Length; i++)
                    {
                        Bitmap src = originals[i];
                        var target = scaled[i] = new Bitmap(Math.Max(1, (int)Math.Round(scale * src.Width)),
                            Math.Max(1, (int)Math.Round(scale * src.Height)), PixelFormat.Format32bppPArgb);
                        using (var small = Graphics.FromImage(target))
                        {
                            ReportInk.Setup(small);
                            small.DrawImage(src, new Rectangle(0, 0, target.Width, target.Height), 0, 0,
                                src.Width, src.Height, GraphicsUnit.Pixel, edge);
                        }
                    }
                }
                return scaled;
            }
            catch
            {
                foreach (var part in scaled) if (part != null) part.Dispose();
                scaled = null;
                throw;
            }
        }

        internal void Draw(Graphics g, double seconds)
        {
            double t = Math.Min(10, Math.Max(0, seconds));
            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                float scale;
                using (var transform = g.Transform) scale = Math.Max(1 / 1200f, Math.Min(1f, transform.Elements[0]));
                var layers = Layers(scale);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(layers[Sky], 0, 0, 1200, 1920);
                g.CompositingMode = CompositingMode.SourceOver;
                Harbour(g, t);
                g.InterpolationMode = InterpolationMode.Bilinear;
                Record(g, t, layers[Disc]);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                Section(g, layers[TitleLayer], 850, t + .46, scale);
                Section(g, layers[MetricLayer], 1210, t - 1.55, scale);
                float u = Section(g, layers[DetailLayer], 1450, t - 3.4, scale);
                if (showBar && u > 0)
                {
                    float y = 1636 + 28 * (1 - u);
                    float x = 84 + 1031 * (float)share * Ease((t - 3.45) / 1.55);
                    Line(g, 84, y, x, y, Color.FromArgb((int)(255 * u), tint), 16);
                    Circle(g, x, y, 14, Color.FromArgb((int)(255 * u), Cream));
                    Glow(g, x, y, 48, Color.FromArgb((int)(170 * u), tint));
                }
                Section(g, layers[FootLayer], 1770, t - 4.7, scale);
            }
            finally { g.Restore(state); }
        }

        public void Dispose()
        {
            if (scaled != null) foreach (var part in scaled) part.Dispose();
            foreach (var image in originals)
                if (image != null) image.Dispose();
        }
    }
}
