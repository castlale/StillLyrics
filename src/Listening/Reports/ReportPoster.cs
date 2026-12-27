using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace StillLyrics
{
    // Both sheets use the original print coordinates. All report-specific state
    // belongs to this one render, so parallel exports cannot exchange names.
    internal sealed partial class ReportPoster
    {
        private readonly Graphics g;
        private readonly Bitmap nightfall;
        private readonly ReportDescription.Snapshot d;
        private readonly ReportDescription.MonthData[] months;
        private readonly bool names;
        private readonly int year, hue;
        private readonly Color ink, accent, highlight, paper, dark, light = ReportInk.ColorOf("#fff6e7");
        private const double Tau = 2 * Math.PI;

        private ReportPoster(Graphics graphics, Bitmap night, ReportDescription description, bool includeNames)
        {
            g = graphics;
            nightfall = night;
            d = description.d;
            names = includeNames;
            year = int.Parse(d.Start.Substring(0, 4), CultureInfo.InvariantCulture);
            months = d.Months.Where(m => m.Ms > 0).ToArray();
            bool month = d.Kind == "month", quarter = d.Kind == "quarter";
            dark = ReportInk.ColorOf(month ? "#241c3a" : quarter ? "#082b35" : "#0a1b33");
            highlight = ReportInk.ColorOf(month ? "#ffcaac" : quarter ? "#ffda8e" : "#ffce88");
            ink = ReportInk.ColorOf(month ? "#302a4e" : quarter ? "#113c42" : "#152d46");
            accent = ReportInk.ColorOf(month ? "#ac454a" : quarter ? "#126f67" : "#ae4825");
            paper = ReportInk.ColorOf(month ? "#fcf1e8" : quarter ? "#f6f4e6" : "#faf3e5");
            hue = month ? 32 : quarter ? -29 : 0;
        }

        internal static void Draw(Graphics g, ReportDescription description, bool names, string sheet)
        {
            if (sheet != "review" && sheet != "insights") throw new ArgumentException("sheet");
            var state = g.Save();
            try
            {
                ReportInk.Setup(g);
                using (var night = ReportInk.LoadNightfall())
                {
                    var p = new ReportPoster(g, night, description, names);
                    uint seed = 17;
                    p.Sky(ref seed);
                    p.Heading(sheet == "insights");
                    p.Paper(ref seed);
                    if (sheet == "insights") p.DrawInsights();
                    else
                    {
                        switch (p.d.Kind)
                        {
                            case "year": p.YearChart(); break;
                            case "quarter": p.QuarterChart(); break;
                            default: p.MonthChart(); break;
                        }
                        p.Highlights();
                    }
                }
            }
            finally { g.Restore(state); }
        }

        private static string Fmt(int value) { return value.ToString("N0", CultureInfo.InvariantCulture); }
        private static string Short(string iso) { return iso.Substring(5).Replace('-', '.'); }
        private static string Duration(long ms)
        {
            if (ms < 3600000) return ListeningStats.Duration(ms);
            long minutes = (ms / 1000 + 30) / 60;
            return (minutes / 60).ToString("N0", CultureInfo.InvariantCulture) + " 小时 " + (minutes % 60).ToString("00") + " 分";
        }
        private string Range()
        {
            return Short(d.First) + " — " + Short(d.Last) + " 有记录" + (d.Ongoing ? " · 截至 " + Short(d.End) : "");
        }

        private float Type(string text, float x, float y, float size, string face, Color color,
            int weight = 500, string align = "left", float limit = 1200)
        {
            return ReportInk.Text(g, text, x, y, size, color, face, weight, align, limit, .01f);
        }

        private void Line(float x1, float y1, float x2, float y2, Color color, float width = 2, bool round = false)
        {
            using (var pen = new Pen(color, width))
            {
                if (round) pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x1, y1, x2, y2);
            }
        }

        private void Circle(float x, float y, float r, Color color, float width = 0)
        {
            if (width > 0)
            {
                using (var pen = new Pen(color, width)) g.DrawEllipse(pen, x-r, y-r, 2*r, 2*r);
            }
            else using (var brush = new SolidBrush(color)) g.FillEllipse(brush, x-r, y-r, 2*r, 2*r);
        }

        private void Star(float x, float y, float r, Color color)
        {
            float w = r * .78f;
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(color))
            {
                path.AddBezier(x, y-r, x, y-r/3, x+w/3, y, x+w, y);
                path.AddBezier(x+w, y, x+w/3, y, x, y+r/3, x, y+r);
                path.AddBezier(x, y+r, x, y+r/3, x-w/3, y, x-w, y);
                path.AddBezier(x-w, y, x-w/3, y, x, y-r/3, x, y-r);
                g.FillPath(brush, path);
            }
        }

        private void Glow(float x, float y, float r, Color color)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(x-r, y-r, 2*r, 2*r);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = color;
                    brush.SurroundColors = new[] { Color.FromArgb(0, color) };
                    g.FillPath(brush, path);
                }
            }
        }

        // Match the original seeded sky and paper edge for every period.
        private static double Next(ref uint seed)
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            return seed / 4294967296.0;
        }

        private void Sky(ref uint seed)
        {
            using (var bg = new SolidBrush(dark)) g.FillRectangle(bg, 0, 0, 1200, 1920);
            const float left = -428, top = 132, scale = .825f;
            var crop = new[] { new PointF(left, top), new PointF(left + 2172*scale, top), new PointF(left, top + 724*scale) };
            using (var attr = ReportInk.Hue(hue))
                g.DrawImage(nightfall, crop, new RectangleF(0, 0, nightfall.Width, nightfall.Height), GraphicsUnit.Pixel, attr);
            var clear = Color.FromArgb(0, dark);
            using (var sky = new LinearGradientBrush(new Point(0, 132), new Point(0, 287), dark, clear))
                g.FillRectangle(sky, 0, 132, 1200, 155);
            using (var sea = new LinearGradientBrush(new Point(0, 515), new Point(0, 724), clear, dark))
                g.FillRectangle(sea, 0, 515, 1200, 209);
            using (var bg = new SolidBrush(dark)) g.FillRectangle(bg, 0, 724, 1200, 8);
            using (var shade = new LinearGradientBrush(new Point(0, 0), new Point(560, 0), Color.FromArgb(209, dark), clear))
                g.FillRectangle(shade, 0, 0, 560, 790);
            for (int i = 0; i < 380; i++)
            {
                double x = Next(ref seed)*1200, y = Next(ref seed)*442;
                if ((y < 112 && (x < 380 || x > 665)) || (x < 500 && y > 126) || (x > 920 && y > 260)
                    || (x-730)*(x-730) + (y-280)*(y-280) < 145*145) continue;
                var color = Color.FromArgb((int)Math.Round((.22 + Next(ref seed)*.6)*255), light);
                float value = (float)Next(ref seed);
                if (i % 37 == 0) Star((float)x, (float)y, 6 + value*5, color);
                else Circle((float)x, (float)y, .55f + value*1.55f, color);
            }
            const float cx = left + 1404*scale, cy = top + 179*scale;
            Glow(cx, cy, 185, ReportInk.ColorOf("#ffbd5a73"));
            Glow(left + 1730*scale, top + 218*scale, 92, ReportInk.ColorOf("#ffd47266"));
            Circle(cx, cy, 64, Color.FromArgb(170, highlight), 1.7f);
            Circle(cx, cy, 130, Color.FromArgb(82, highlight), 1);
            long high = d.Hours.Max();
            for (int i = 0; i < d.Hours.Length; ++i)
            {
                double a = i * Tau/24 - Math.PI/2;
                float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a);
                long ms = d.Hours[i];
                if (ms == 0) { Circle(cx + dx*73, cy + dy*73, 2, Color.FromArgb(96, highlight)); continue; }
                float len = 76 + (float)ms/high * 49;
                Line(cx+72*dx, cy+72*dy, cx+len*dx, cy+len*dy, ms == high ? light : highlight, 4.2f, true);
                if (ms == high) Star(cx+(len+11)*dx, cy+(len+11)*dy, 9, light);
            }
            Star(555, 335, 11, highlight);
            Star(923, 159, 12, highlight);
            Star(880, 210, 6, light);
        }

        private void Heading(bool insights)
        {
            int[] bars = { 8, 23, 40, 30, 16, 7 };
            for (int i = 0; i < bars.Length; i++)
                Line(77+i*9, 77-bars[i]/2f, 77+i*9, 77+bars[i]/2f, highlight, 5, true);
            ReportInk.Text(g, "StillLyrics", 140, 91, 45, light, "Georgia", italic:true);
            bool month = d.Kind == "month", quarter = d.Kind == "quarter";
            string edition = year + " 年" + (month ? " " + d.Months[0].Month + " 月" :
                quarter ? " 第" + "一二三四"[(d.Months[0].Month - 1)/3] + "季度" : "");
            Type(edition + "   /   听歌" + (insights ? "分析" : month ? "月报" : quarter ? "季报" : "年报"),
                1126, 87, 31, "sans", light, 500, "right");
            if (insights) return;
            string title = "这一年，音乐陪了我", unit = "天";
            int value = d.Days;
            if (quarter)
            {
                title = "这一季，音乐陪了我";
                if (months.Length == 3 && d.SharedSongs > 0)
                { title = "三个月都在听的歌"; value = d.SharedSongs; unit = "首"; }
            }
            if (month)
            {
                title = "这个月，音乐陪了我";
                if (d.Streak.Days > 1) { title = "这个月，我连续听了"; value = d.Streak.Days; }
            }
            Type(title, 73, 222, 47, "book", light, 600, "left", 482);
            float len = Type(Fmt(value), 65, 449, 249, "num", highlight, 400, "left", 417);
            Type(unit, 86+len, 438, 74, "book", light, 600, "left", 90);
            Type(Range(), 78, 530, 33, "sans", light, 400);
            string[] values = { Duration(d.TotalMs), Fmt(d.PlayCount), Fmt(d.SongCount), Fmt(d.ArtistCount) };
            string[] labels = { "听歌时长", "播放次数", "听过的歌", "听过的艺人" };
            int[] pos = { 226, 536, 796, 1021 }, edges = { 0, 409, 670, 915 };
            for (int i = 0; i < 4; i++)
            {
                if (i > 0) Line(edges[i], 634, edges[i], 721, Color.FromArgb(64, Color.White), 1.5f);
                Type(values[i], pos[i], 673, i == 0 ? 40 : 57, i == 0 ? "book" : "num", light,
                    i == 0 ? 600 : 400, "center", i == 0 ? 332 : 192);
                Type(labels[i], pos[i], 727, 29, "sans", Color.FromArgb(226, 228, 229), 400, "center", 188);
            }
        }

        private void Paper(ref uint seed)
        {
            var edge = new PointF[404];
            edge[0] = new PointF(0, 1920);
            edge[1] = new PointF(0, 793);
            for (int x = 0; x <= 1200; x += 3)
                edge[x/3+2] = new PointF(x, 791 + (float)(Next(ref seed)*5 + Math.Sin(x/55.0)*2));
            edge[403] = new PointF(1200, 1920);
            using (var brush = new SolidBrush(paper)) g.FillPolygon(brush, edge);
            using (var grain = new Bitmap(384, 384, PixelFormat.Format32bppPArgb))
            using (var tile = Graphics.FromImage(grain))
            using (var brown = new SolidBrush(ReportInk.ColorOf("#88664b10")))
            using (var umber = new SolidBrush(ReportInk.ColorOf("#684c370d")))
            {
                uint speck = 293;
                for (int i = 0; i < 4600; ++i)
                {
                    int side = i % 3 == 0 ? 2 : 1;
                    tile.FillRectangle(i % 2 == 0 ? umber : brown, (int)(Next(ref speck)*384),
                        (int)(Next(ref speck)*384), side, side);
                }
                using (var grainBrush = new TextureBrush(grain)) g.FillRectangle(grainBrush, 0, 800, 1200, 1120);
            }
        }

        private void Chapter(string title, string caption)
        {
            Star(91, 895, 20, accent);
            Type(title, 128, 913, 50, "book", ink, 700);
            Type(caption, 1128, 908, 32, "sans", accent, 600, "right", 630);
        }

        private void YearChart()
        {
            var best = months.OrderByDescending(m => m.Ms).First();
            bool tied = months.Count(m => m.Ms == best.Ms) > 1;
            Chapter("听歌年历", best.Month + " 月" + (tied ? "并列" : "") + "听得最久   " + Duration(best.Ms));
            long max = d.Daily.Max();
            int n = months.Length, rows = n <= 5 ? 1 : 2, cols = (n+rows-1)/rows;
            float block = 1056f/cols, pitch = rows == 1 ? Math.Min(35f, block/7.65f) : 19f;
            for (int i = 0; i < n; i++)
            {
                var m = months[i];
                var first = new DateTime(year, m.Month, 1);
                int start = first.DayOfYear - 1, end = DateTime.DaysInMonth(year, m.Month);
                int offset = ((int)first.DayOfWeek + 6) % 7;
                float x = 72 + (i%cols+.5f)*block, y = (rows == 1 ? 1007 : 981) + i/cols*178;
                Type(m.Month + " 月", x, y, rows == 1 ? 36 : 28, "sans", m.Ms == best.Ms ? accent : ink, 600, "center", 130);
                for (int j = 0; j < end && j+start < d.Daily.Length; ++j)
                {
                    double v = (double)d.Daily[j+start]/max;
                    float px = x + ((j+offset)%7-3)*pitch, py = y + pitch*(1.3f+(j+offset)/7);
                    float r = pitch*.35f;
                    if (v == 0) Circle(px, py, r*.72f, Color.FromArgb(85, ink), 1.5f);
                    else Circle(px, py, r, Color.FromArgb((int)Math.Round(255*(.35+.65*Math.Sqrt(v))), v > .60 ? accent : ink));
                }
            }
            Type(n + " 个月有记录    ○  当天无记录", 74, 1340, 29, "sans", ink);
            Type("短", 894, 1340, 28, "sans", ink);
            var colors = new[] { Color.FromArgb(102, ink), Color.FromArgb(170, ink), Color.FromArgb(229, ink), accent };
            for (int i = 0; i < colors.Length; i++) Circle(953+i*39, 1329, 12, colors[i]);
            Type("长", 1128, 1340, 28, "sans", ink, 500, "right");
        }

        private void QuarterChart()
        {
            long max = d.Daily.Max();
            Chapter("每月听了多久", d.Days + " 天有音乐   ·   每一格代表一天");
            float gap = 1056f / d.Months.Length;
            int day = 0;
            for (int i = 0; i < d.Months.Length; i++)
            {
                var m = d.Months[i];
                int count = DateTime.DaysInMonth(year, m.Month);
                float x = 72 + (i+.5f)*gap;
                const int y = 1110;
                Circle(x, y, 78, Color.FromArgb(61, ink), 1.5f);
                for (int j = 0; j < count && day < d.Daily.Length; j++, day++)
                {
                    long ms = d.Daily[day];
                    double a = j*Tau/count - Math.PI/2;
                    float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a), len = 92 + (float)ms/max*53;
                    if (ms == 0) Circle(x+89*dx, y+89*dy, 3, Color.FromArgb(85, ink));
                    else Line(x+87*dx, y+87*dy, x+len*dx, y+len*dy, ms == max ? Color.FromArgb(196, 101, 50) : accent, 8, true);
                }
                Type(m.Month + "月", x, y+15, 43, "book", ink, 600, "center", 147);
                Type(m.Ms > 0 ? Duration(m.Ms) : "无记录", x, 1301, 34, "sans", ink, 600, "center", gap-12);
                if (m.Ms > 0) Type(m.Days + " 天    " + Fmt(m.SongCount) + " 首", x, 1350, 29, "sans", accent, 500, "center", gap-12);
            }
        }

        private void MonthChart()
        {
            long max = d.Hours.Max();
            int h = Array.IndexOf(d.Hours, max);
            bool tied = d.Hours.Count(ms => ms == max) > 1;
            Chapter("一天里的音乐", h.ToString("00") + ":00 – " + (h+1).ToString("00") + ":00  " + (tied ? "并列" : "") + "听得最久");
            const int bottom = 1209;
            Line(72, bottom, 1128, bottom, Color.FromArgb(66, ink));
            for (int i = 0; i < d.Hours.Length; ++i)
            {
                long ms = d.Hours[i];
                if (ms == 0) continue;
                float x = 94 + i*44, height = Math.Max(5, 207f*ms/max), y = bottom-height;
                float radius = Math.Min(13, height);
                using (var b = new SolidBrush(ms == max ? accent : ink))
                using (var path = new GraphicsPath())
                {
                    path.AddLine(x-13, bottom, x-13, y+radius);
                    path.AddArc(x-13, y, radius*2, radius*2, 180, 90);
                    path.AddArc(x+13-radius*2, y, radius*2, radius*2, 270, 90);
                    path.AddLine(x+13, y+radius, x+13, bottom);
                    path.CloseFigure();
                    g.FillPath(b, path);
                }
                if (ms == max) Star(x, y-24, 15, accent);
            }
            foreach (int i in new[] { 0, 6, 12, 18, 23 })
                Type(i.ToString("00") + " 时", 94 + i*44, 1262, 28, "sans", ink, 500, "center", 98);
            Type(d.Days + " 天有音乐    ·    听歌日均 " + ReportDescription.Average(d.TotalMs, d.Days),
                73, 1340, 30, "sans", ink, 500, "left", 685);
            Type("按播放结束时段累计", 1128, 1340, 28, "sans", ink, 400, "right");
        }

        private void Record()
        {
            const int cx = 223, cy = 1583;
            // A blurred shadow under the disc and an angular sheen over the grooves.
            for (int r = 117; r <= 183; r += 2)
            {
                int alpha = (int)Math.Round(5.3 * Math.Exp(-(r-150)*(r-150)/242.0));
                if (alpha > 0) Circle(cx, cy+11, r, Color.FromArgb(alpha, 16, 25, 36));
            }
            Circle(cx, cy, 150, Color.FromArgb(10, 21, 33));
            using (var disc = VinylSheen()) g.DrawImage(disc, cx-147, cy-147, 294, 294);
            for (int r = 63; r < 147; r += 3) Circle(cx, cy, r, Color.FromArgb(46, 255, 244, 225), .86f);
            for (int r = 64; r < 146; r += 21) Circle(cx, cy, r, Color.FromArgb(128, 8, 15, 32), 2.6f);
            Circle(cx, cy, 59, highlight);
            var state = g.Save();
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx-54, cy-54, 108, 108);
                g.SetClip(path, CombineMode.Intersect);
                g.DrawImage(nightfall, new Rectangle(cx-54, cy-54, 108, 108), 1275, 20, 655, 655, GraphicsUnit.Pixel);
            }
            g.Restore(state);
            Circle(cx, cy, 8, paper);
        }

        // GDI+ has linear and path gradients but no conic brush. Interpolate the
        // ten original colour stops in polar coordinates at the print resolution.
        private Bitmap VinylSheen()
        {
            var colors = new[] { Color.FromArgb(16, 27, 41), ink, Color.FromArgb(14, 23, 38), Color.FromArgb(70, 83, 103),
                Color.FromArgb(19, 30, 46), Color.FromArgb(12, 23, 35), ink, Color.FromArgb(81, 96, 113),
                Color.FromArgb(27, 44, 57), Color.FromArgb(16, 27, 41) };
            const int side = 294;
            var pixels = new int[side*side];
            for (int y = 0; y < side; ++y)
            for (int x = 0; x < side; ++x)
            {
                double dx = x-146.5, dy = y-146.5;
                if (dx*dx + dy*dy > 147*147) continue;
                double t = (Math.Atan2(dy, dx) - .3 + Tau) % Tau / Tau * 9;
                int i = (int)t;
                var a = colors[i];
                var b = colors[i+1];
                double f = t-i;
                pixels[y*side+x] = Color.FromArgb((int)(a.R+(b.R-a.R)*f+.5), (int)(a.G+(b.G-a.G)*f+.5),
                    (int)(a.B+(b.B-a.B)*f+.5)).ToArgb();
            }
            var image = new Bitmap(side, side, PixelFormat.Format32bppArgb);
            var data = image.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.WriteOnly, image.PixelFormat);
            try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
            finally { image.UnlockBits(data); }
            return image;
        }

        private string Label(string text, float width, float size = 34)
        {
            if (String.IsNullOrEmpty(text)) return "";
            if (ReportInk.Measure(g, text, size, "sans", 600) <= width) return text;
            var offsets = StringInfo.ParseCombiningCharacters(text);
            int low = 0, high = offsets.Length - 1;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (ReportInk.Measure(g, text.Substring(0, offsets[mid]) + "…", size, "sans", 600) <= width) low = mid;
                else high = mid - 1;
            }
            return text.Substring(0, offsets[low]) + "…";
        }

        private string Credit(ReportDescription.Track track, float width, float size)
        {
            if (String.IsNullOrEmpty(track.Title)) return Label(track.Artist, width, size);
            string suffix = " · " + Label(track.Artist, width*.43f, size);
            return Label(track.Title, width - ReportInk.Measure(g, suffix, size, "sans", 600), size) + suffix;
        }

        private void TiedNames(string[] titles, ReportDescription.Track[] top, string[] values)
        {
            var groups = top.Select(t => t.Leaders ?? new[] { t }).ToArray();
            int[] lines = { 1, 1, 1 };
            // Guarantee one line per category before allocating spare lines.
            for (int k = 0; k < 4; k++)
            {
                int i = 0;
                while (i < 3 && lines[i] >= groups[i].Length) ++i;
                if (i == 3) break;
                ++lines[i];
            }
            int pitch = Math.Min(48, 310 / lines.Sum());
            float slack = (372 - pitch*lines.Sum())/3f, y = 1393;
            for (int i = 0; i < 3; i++)
            {
                float height = lines[i]*pitch + slack, mid = y + height/2;
                if (i > 0) Line(74, y, 1126, y, Color.FromArgb(50, ink), 1.4f);
                bool more = top[i].Ties > lines[i], room = height > 100 && top[i].Ties > 1;
                string tied = Fmt(top[i].Ties) + (i == 2 ? " 位" : " 首") + "并列";
                Type(titles[i], 74, mid-(room ? 20 : 4), 25, "sans", ink, 500, "left", 252);
                Type(values[i] + (room || top[i].Ties == 1 ? "" : " · " + tied),
                    74, mid+(room ? 14 : 27), 30, "sans", accent, 600, "left", 252);
                if (room) Type(tied + (more ? "，列出 " + lines[i] + " 项" : ""), 74, mid+42, 23, "sans", ink, 400, "left", 252);
                for (int j = 0; j < lines[i]; j++)
                {
                    float baseline = mid + (j-(lines[i]-1)/2f)*pitch + 11;
                    Type(Credit(groups[i][j], 790, 32), 337, baseline, 32, "sans", ink, 600, "left", 790);
                }
                y += height;
            }
        }

        private void Highlights()
        {
            Line(74, 1391, 1126, 1391, Color.FromArgb(64, ink));
            var titles = new[] { "播放最多的歌", "听过天数最多的歌", "听得最久的艺人" };
            var top = new[] { d.TopPlays, d.TopDays, d.TopArtist };
            var values = new[] { Fmt(d.TopPlays.Count) + " 次", d.TopDays.Days + " 天", Duration(d.TopArtist.Ms) };
            if (names && top.Any(t => t.Ties > 1)) TiedNames(titles, top, values);
            else
            {
                Record();
                for (int i = 0; i < 3; i++)
                {
                    int y = 1480 + i*108;
                    if (i > 0) Line(427, y-68, 1126, y-68, Color.FromArgb(39, ink), 1.5f);
                    string caption = titles[i] + (top[i].Ties > 1 ? " · " + Fmt(top[i].Ties) + (i < 2 ? " 首" : " 位") + "并列" : "");
                    if (names)
                    {
                        Type(caption, 428, y-17, 26, "sans", ink, 400, "left", 378);
                        Type(Credit(top[i], 687, 34), 428, y+27, 34, "sans", ink, 600, "left", 690);
                    }
                    else Type(caption, 428, y+5, 34, "sans", ink, 500, "left", i == 2 ? 378 : 475);
                    Type(values[i], 1127, y+(names ? -12 : 6), names ? 31 : 37, "book", accent, 700, "right", 302);
                }
            }
            string note;
            if (d.Kind == "year" && d.Streak.Days > 1)
                note = Short(d.Streak.Start) + " — " + Short(d.Streak.End) + "    连续 " + d.Streak.Days + " 天有音乐相伴";
            else if (d.Kind == "quarter" && d.SharedArtists > 0 && months.Length == 3)
                note = "有 " + Fmt(d.SharedArtists) + " 位艺人，三个月我都在听";
            else if (d.RepeatSongs > 0) note = "有 " + Fmt(d.RepeatSongs) + " 首歌，在不同的日子里又响起";
            else note = "有音乐的日子，平均听了 " + ReportDescription.Average(d.TotalMs, d.Days);
            Line(74, 1772, 1126, 1772, Color.FromArgb(64, ink));
            Type(note, 74, 1856, 36, "book", ink, 600, "left", 860);
            long max = d.Hours.Max();
            for (int i = 0; i < d.Hours.Length; i++)
            {
                float x = 950 + i*7.5f, half = 2 + (float)d.Hours[i]/max*29;
                Line(x, 1840-half, x, 1840+half, accent, 4.8f, true);
            }
        }
    }
}
