using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace StillLyrics
{
    // Geometry is expressed in 96-dpi layout units, including the 900 x 360 print composition.
    internal static class Nightfall
    {
        internal static readonly Color Gold = Color.FromArgb(255, 208, 147);
        private static readonly Color Cream = Color.FromArgb(255, 244, 228);
        private static readonly Color Sky = Color.FromArgb(11, 26, 49);
        private static readonly Color Sea = Color.FromArgb(13, 26, 44);
        private static readonly string Sans = Typeface("HarmonyOS Sans SC", "Microsoft YaHei UI");
        private static readonly string Serif = Typeface("Noto Serif SC SemiBold", "Noto Serif SC", "STSong", "SimSun");
        private static readonly string Numeral = Typeface("Noto Serif SC Medium", "Noto Serif SC", "STSong", "Georgia");

        private static string Typeface(params string[] options)
        {
            foreach (string name in options)
            {
                try { using (var face = new FontFamily(name)) return name; }
                catch (ArgumentException) { }
            }
            return SystemFonts.MessageBoxFont.Name;
        }

        internal static void Prepare(Graphics g, float scale)
        {
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.TextContrast = 0;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        private static float Clamp(float v, float low, float high)
        {
            return Math.Max(low, Math.Min(v, high));
        }

        private static LinearGradientBrush Gradient(float start, float end, Color top, Color middle, Color bottom, float at)
        {
            var brush = new LinearGradientBrush(new PointF(0, start), new PointF(0, end), top, bottom);
            brush.InterpolationColors = new ColorBlend { Colors = new[] { top, middle, bottom },
                Positions = new[] { 0f, at, 1f } };
            return brush;
        }

        private static void Glow(Graphics g, float x, float y, float radius, Color center, float plateau)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(x - radius, y - radius, radius * 2, radius * 2);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = center;
                    brush.SurroundColors = new[] { Color.FromArgb(0, center) };
                    brush.FocusScales = new PointF(plateau, plateau);
                    g.FillPath(brush, path);
                }
            }
        }

        internal static Bitmap Illustration()
        {
            using (var stream = typeof(Nightfall).Assembly.GetManifestResourceStream("StillLyrics.Panel.nightfall.png"))
            using (var picture = Image.FromStream(stream)) return new Bitmap(picture);
        }

        internal static void Scene(Graphics g, float w, float h, Image picture, bool showMoon)
        {
            float iw = Math.Min(w, h * 3.23f), ih = iw / 3, left = w - iw, cy = h * .237f, top = cy - ih * .246f;
            g.Clear(Sky);
            g.DrawImage(picture, left, top, iw, ih);
            if (left > 0)
            {
                using (var edge = new LinearGradientBrush(new PointF(left, 0), new PointF(left + iw * .4f, 0),
                    Sky, Color.FromArgb(0, Sky))) g.FillRectangle(edge, left, 0, iw * .4f, h);
            }
            float bottom = Math.Min(top + ih, h);
            using (var wash = Gradient(h * .5f, bottom, Color.FromArgb(0, 10, 25, 46),
                Color.FromArgb(179, 10, 25, 46), Sea, .48f))
                g.FillRectangle(wash, 0, h * .5f, w, bottom - h * .5f);
            if (bottom < h)
                using (var ink = new SolidBrush(Sea)) g.FillRectangle(ink, 0, bottom, w, h - bottom);
            if (top > 0)
                using (var sky = new LinearGradientBrush(new PointF(0, top), new PointF(0, top + h * .08f),
                    Sky, Color.FromArgb(0, Sky))) g.FillRectangle(sky, 0, top, w, h * .08f);
            if (showMoon)
                Glow(g, left + iw * .64635f, cy, iw * .02995f * 2.38f, Color.FromArgb(74, 255, 180, 95), 1 / 2.38f);
        }

        private static void Moon(Graphics g, float w, float h, long[] bins, long max, int active)
        {
            float iw = Math.Min(w, h * 3.23f), cx = w - iw + iw * .64635f, cy = h * .237f, radius = iw * .02995f;
            float inner = radius * 1.23f + 1;
            using (var pen = new Pen(Cream, Clamp(3.6f * radius / bins.Length, 1, 2.2f)))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                for (int i = 0; i < bins.Length; i++)
                {
                    float ratio = bins[i] / (float)max;
                    if (ratio == 0 && i != active) continue;
                    double angle = i * 2 * Math.PI / bins.Length - Math.PI / 2;
                    float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
                    float tip = inner + (ratio > 0 ? 1.6f + ratio * radius * .84f : 0);
                    pen.Color = i == active ? Color.FromArgb(255, 243, 203) :
                        Color.FromArgb((int)(153 + 102 * ratio), 255, 205, 139);
                    g.DrawLine(pen, cx + c * inner, cy + s * inner, cx + c * tip, cy + s * tip);
                    if (i != active) continue;
                    float x = cx + c * (tip + 3), y = cy + s * (tip + 3);
                    Glow(g, x, y, 5, Color.FromArgb(118, 255, 186, 99), 0);
                    using (var ink = new SolidBrush(Color.FromArgb(255, 242, 207)))
                        g.FillEllipse(ink, x - 2.1f, y - 2.1f, 4.2f, 4.2f);
                }
            }
        }

        // GDI+ places strings from the top. The original composition aligns mixed fonts on a shared baseline.
        private static float Width(Graphics g, string text, Font font)
        {
            using (var format = StringFormat.GenericTypographic)
                return g.MeasureString(text, font, PointF.Empty, format).Width;
        }

        private static float Write(Graphics g, string text, float x, float baseline, Font font, Color color, float spacing = 0)
        {
            var family = font.FontFamily;
            float top = baseline - font.Size * family.GetCellAscent(font.Style) / family.GetEmHeight(font.Style);
            using (var format = StringFormat.GenericTypographic)
            using (var ink = new SolidBrush(color))
            {
                format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                if (spacing == 0)
                {
                    g.DrawString(text, font, ink, x, top, format);
                    return x + g.MeasureString(text, font, PointF.Empty, format).Width;
                }
                foreach (char c in text)
                {
                    string part = c.ToString();
                    g.DrawString(part, font, ink, x, top, format);
                    x += g.MeasureString(part, font, PointF.Empty, format).Width + spacing;
                }
                return x;
            }
        }

        private static string Number(int value)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        private static string Duration(long ms)
        {
            long minutes = (ms / 1000 + 30) / 60;
            return ms < 3600000 ? ListeningStats.Duration(ms) :
                (minutes / 60).ToString("N0", CultureInfo.InvariantCulture) + " 小时 " + (minutes % 60).ToString("00") + " 分";
        }

        private static string Dates(ListeningStats s)
        {
            return s.Start.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture) +
                (s.Start == s.End ? "" : "  —  " + s.End.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture));
        }

        private static string[] Facts(ListeningStats s)
        {
            return new[] { Duration(s.Total), Number(s.Plays.Count) + " 次播放",
                Number(s.Songs.Count) + " 首歌", Number(s.Artists.Count) + " 位艺人" };
        }

        internal static void Timeline(Graphics g, float w, float h, float edge, ListeningStats stats, int peak, int active)
        {
            long[] bins = stats.Values;
            int n = bins.Length;
            long high = Math.Max(1, bins[peak]);
            Moon(g, w, h, bins, high, active);
            float f = Clamp(Math.Min(w / 68, h / 22), 11, 16);
            float bottom = (float)Math.Round(h - f * 2.6), top = (float)Math.Round(h * .714);
            float available = w - edge * 2, step = available / n, bw = Clamp(step * .60f, 1.1f, Math.Min(w / 44, 19));
            float textY = top - f * .89f, labelStart;
            string unit = stats.Unit == "小时" ? "分时" : stats.Unit == "天" ? "每日" : stats.Unit == "月" ? "每月" : "每年";
            using (var font = new Font(Sans, f, GraphicsUnit.Pixel))
                labelStart = Write(g, unit + "听歌时长", edge, textY, font, Color.FromArgb(197, 212, 230)) + 14;
            using (var ink = new SolidBrush(Color.FromArgb(79, 175, 200, 230)))
                g.FillRectangle(ink, edge, bottom, available, 1);
            using (var gradient = Gradient(top, bottom, Color.FromArgb(230, 242, 255), Color.FromArgb(155, 186, 216),
                Color.FromArgb(112, 145, 179), .77f))
            using (var mark = new SolidBrush(Color.FromArgb(255, 207, 145)))
            using (var best = new SolidBrush(Color.FromArgb(210, 165, 111)))
            {
                for (int i = 0; i < n; i++)
                {
                    if (bins[i] == 0) continue;
                    float x = edge + (i + .5f) * step - bw / 2;
                    float height = Math.Max(1, bins[i] / (float)high * (bottom - top));
                    if (i == active)
                    {
                        using (var matrix = g.Transform)
                        using (var light = new Pen(Color.FromArgb(11, 255, 196, 113)))
                        {
                            float px = 1 / matrix.Elements[0];
                            light.LineJoin = LineJoin.Round;
                            for (int r = 1; r <= 7; r++)
                            {
                                light.Width = 2 * r * px;
                                g.DrawRectangle(light, x, bottom - height, bw, height);
                            }
                        }
                    }
                    Brush bar = i == active ? mark : bins[i] == high ? best : (Brush)gradient;
                    g.FillRectangle(bar, x, bottom - height, bw, height);
                }
            }

            string rank = bins[active] == high ? bins.Count(v => v == high) > 1 ? "并列最高  " : "最高  " : "";
            string text = rank + stats.Labels[active] + "   " + Duration(bins[active]);
            float cx = edge + (active + .5f) * step, cy = bottom - bins[active] / (float)high * (bottom - top);
            using (var font = new Font(Sans, f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var pen = new Pen(Color.FromArgb(201, Gold)))
            using (var dot = new SolidBrush(Gold))
            {
                float tw = Width(g, text, font), tx = Clamp(cx - tw / 2, labelStart, w - edge - tw);
                Write(g, text, tx, textY, font, Gold);
                g.DrawLines(pen, new[] { new PointF(Clamp(cx, tx + 3, tx + tw - 3), textY + 4),
                    new PointF(cx, top - 3), new PointF(cx, cy) });
                g.FillEllipse(dot, cx - 2.3f, cy - 2.3f, 4.6f, 4.6f);
            }
            int ticks = Math.Max(2, Math.Min(n, (int)(available / (stats.Unit == "月" ? 62 : 80))));
            using (var font = new Font("Segoe UI", f - .5f, GraphicsUnit.Pixel))
            {
                for (int j = 0; j < Math.Min(n, ticks); j++)
                {
                    int i = (int)Math.Round(j * (n - 1d) / (ticks - 1), MidpointRounding.AwayFromZero);
                    string label = stats.Labels[i];
                    float width = Width(g, label, font);
                    float x = Clamp(edge + (i + .5f) * step - width / 2, edge, w - edge - width);
                    Write(g, label, x, bottom + f * 1.58f, font, i == active ? Gold : Color.FromArgb(180, 196, 215));
                }
            }
        }

        internal static void Print(Graphics g, float w, float edge, ListeningStats stats)
        {
            using (var heading = new Font(Sans, 14, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var dates = new Font(Sans, 14, GraphicsUnit.Pixel))
            using (var title = new Font(Serif, 38, GraphicsUnit.Pixel))
            using (var number = new Font(Numeral, 74, GraphicsUnit.Pixel))
            using (var detail = new Font(Sans, 16, GraphicsUnit.Pixel))
            using (var wordmark = new Font("Georgia", 17, FontStyle.Italic, GraphicsUnit.Pixel))
            {
                float x = Write(g, "听 歌 回 顾", edge, 49, heading, Gold);
                Write(g, "—    " + Dates(stats), x + 16, 49, dates, Color.FromArgb(218, 228, 239));
                x = Write(g, "有音乐的", edge, 139, title, Cream);
                x = Write(g, Number(stats.Days), x + 14, 139, number, Gold);
                Write(g, "天", x + 14, 139, title, Cream);
                Write(g, string.Join("     ", Facts(stats)), edge, 185, detail, Color.FromArgb(255, 241, 223));
                Write(g, "StillLyrics", w - edge - Width(g, "StillLyrics", wordmark), 42, wordmark, Color.FromArgb(244, 223, 191));
            }
        }

        internal static void Heading(Graphics g, float w, float h, float edge, ListeningStats stats, int period,
            bool recording, bool loaded)
        {
            bool compact = h < 220, narrow = w <= 660;
            float issueSize = narrow ? 11 : Clamp(w * .0143f, 12, 15);
            float gap = narrow ? 8 : 12, y = h * (compact ? .06f : .088f);
            using (var label = new Font(Sans, issueSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var dates = new Font("Segoe UI", issueSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var rule = new SolidBrush(Color.FromArgb(163, 230, 208, 176)))
            {
                float baseline = y + 9 + issueSize * .36f;
                float x = Write(g, "听歌回顾", edge, baseline, label, Gold, issueSize * .21f);
                g.FillRectangle(rule, (float)Math.Round(x + gap), (float)Math.Round(y + 8.5f), 28, 1);
                if (stats != null)
                    Write(g, Dates(stats).Replace("  —  ", " — "), x + 28 + 2 * gap, baseline + 1, dates,
                        Color.FromArgb(225, 232, 241), issueSize * .034f);
            }
            bool populated = stats != null && stats.Plays.Count > 0;
            y += 18 + h * (compact ? .03f : .044f);
            float titleSize = Clamp(Math.Min(w * .04f, h * .119f), 24, 51);
            float factSize = narrow ? 11 : Clamp(w * .0151f, 12, 17);
            if (!populated)
            {
                string heading = !loaded ? "正在读取听歌记录" : stats == null ? "暂时无法读取记录" :
                    period == 1 ? "今天还没听歌" : "这段时间没有记录";
                string hint = period != -1 ? "换个时段，看看以前听过的歌。" : recording ?
                    "正在记录。播放音乐后，回顾会自动更新。" : "开启本机记录，或通过右上角「…」导入 Spotify 历史。";
                using (var title = new Font(Serif, titleSize, GraphicsUnit.Pixel))
                    Write(g, heading, edge, y + titleSize, title, Cream, titleSize * .025f);
                if (stats != null)
                    using (var small = new Font(Sans, factSize, GraphicsUnit.Pixel))
                        Write(g, hint, edge, y + titleSize * 1.25f + h * .045f + factSize, small, Color.FromArgb(209, 219, 234));
                return;
            }

            string prefix = "有音乐的", count = Number(stats.Days), suffix = "天";
            if (period == 1)
            {
                string time = Duration(stats.Total);
                int end = time.IndexOf(' ');
                prefix = "今天听了";
                count = time.Substring(0, end);
                suffix = time.Substring(end + 1);
            }
            using (var title = new Font(Serif, titleSize, GraphicsUnit.Pixel))
            {
                if (count == "<")
                {
                    Write(g, prefix + " < " + suffix, edge, y + titleSize, title, Cream, titleSize * .025f);
                    y += titleSize * 1.25f;
                }
                else
                {
                    float baselineTitle = y + titleSize * 1.84f;
                    using (var number = new Font(Numeral, titleSize * 1.97f, GraphicsUnit.Pixel))
                    {
                        float x = Write(g, prefix, edge, baselineTitle, title, Cream, titleSize * .025f);
                        x = Write(g, count, x + number.Size * .16f, baselineTitle - 1, number, Gold, -number.Size * .045f);
                        Write(g, suffix, x + number.Size * .16f, baselineTitle, title, Cream, titleSize * .025f);
                    }
                    y += titleSize * 2.05f;
                }
            }
            y += h * (compact ? .04f : .045f);
            float numSize = factSize * (narrow ? 1.16f : w <= 760 ? 1.24f : 1.38f);
            float space = narrow ? 9 : w <= 760 ? 14 : Clamp(w * .0235f, 12, 42);
            using (var label = new Font(Sans, factSize, GraphicsUnit.Pixel))
            using (var number = new Font("Segoe UI", numSize, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                float x = edge;
                foreach (string fact in Facts(stats).Skip(period == 1 ? 1 : 0))
                {
                    foreach (string token in Regex.Split(fact, @"(\d[\d,]*)"))
                    {
                        string part = token.Trim();
                        if (part.Length == 0) continue;
                        if (char.IsDigit(part[0]))
                            x = Write(g, part, x, y + numSize * .86f, number, Cream) + (narrow ? 2 : 4);
                        else
                        {
                            x = Write(g, part, x, y + numSize * .86f, label, Color.FromArgb(209, 219, 234));
                            if (token.EndsWith(" ", StringComparison.Ordinal)) x += factSize * .25f;
                        }
                    }
                    x += space;
                }
            }
        }
    }
}
