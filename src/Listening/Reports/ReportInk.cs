using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

namespace StillLyrics
{
    // All artwork uses print pixels and alphabetic baselines. The target chooses
    // the transform for a poster, a live preview or a video frame.
    internal static class ReportInk
    {
        internal static Bitmap LoadNightfall()
        {
            using (var stream = typeof(ReportInk).Assembly.GetManifestResourceStream("StillLyrics.Panel.nightfall.png"))
            using (var source = new Bitmap(stream)) return new Bitmap(source);
        }

        internal static void Setup(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        internal static Color ColorOf(string hex)
        {
            var value = hex.TrimStart('#');
            int rgb = int.Parse(value.Substring(0, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int alpha = value.Length == 8 ? int.Parse(value.Substring(6), NumberStyles.HexNumber, CultureInfo.InvariantCulture) : 255;
            return Color.FromArgb((alpha << 24) | rgb);
        }

        // CSS hue-rotate in sRGB. GDI+ multiplies a row vector, hence the transposed coefficients.
        internal static ImageAttributes Hue(float degrees)
        {
            var radians = degrees * Math.PI / 180;
            float c = (float)Math.Cos(radians), s = (float)Math.Sin(radians);
            var attributes = new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix(new[] {
                new[] { .213f + .787f*c - .213f*s, .213f - .213f*c + .143f*s, .213f - .213f*c - .787f*s, 0, 0 },
                new[] { .715f - .715f*c - .715f*s, .715f + .285f*c + .140f*s, .715f - .715f*c + .715f*s, 0, 0 },
                new[] { .072f - .072f*c + .928f*s, .072f - .072f*c - .283f*s, .072f + .928f*c + .072f*s, 0, 0 },
                new[] { 0f, 0, 0, 1, 0 }, new[] { 0f, 0, 0, 0, 1 }
            }));
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            return attributes;
        }

        private static string Resolve(string preferred, string fallback)
        {
            using (var font = new Font(preferred, 12, GraphicsUnit.Pixel))
                return font.Name.Equals(preferred, StringComparison.OrdinalIgnoreCase) ? preferred : fallback;
        }

        private static readonly string Sans = Resolve("HarmonyOS Sans SC", "Microsoft YaHei UI");
        private static readonly string Book = Resolve("Noto Serif SC", "SimSun");
        internal static Font Face(string family, float size, int weight, bool italic)
        {
            string name = family == "sans" ? Sans : family == "num" ? "Times New Roman" :
                family == "serif" || family == "book" ? Book : family;
            var style = weight >= 600 ? FontStyle.Bold : FontStyle.Regular;
            if (italic) style |= FontStyle.Italic;
            return new Font(name, size, style, GraphicsUnit.Pixel);
        }

        private static StringFormat Format()
        {
            var format = StringFormat.GenericTypographic;
            format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
            return format;
        }

        internal static float Measure(Graphics g, string text, float size, string family = "sans", int weight = 400, bool italic = false)
        {
            if (String.IsNullOrEmpty(text)) return 0;
            using (var font = Face(family, size, weight, italic))
            using (var format = Format()) return g.MeasureString(text, font, PointF.Empty, format).Width;
        }

        internal static float Text(Graphics g, string text, float x, float baseline, float size, Color color,
            string family = "sans", int weight = 400, string align = "left", float maxWidth = 0, float minScale = .6f, bool italic = false)
        {
            if (String.IsNullOrEmpty(text) || size <= 0) return 0;
            text = text.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
            using (var font = Face(family, size, weight, italic))
            using (var format = Format())
            using (var brush = new SolidBrush(color))
            using (var face = font.FontFamily)
            {
                float width = g.MeasureString(text, font, PointF.Empty, format).Width;
                float sx = maxWidth > 0 && width > maxWidth ? Math.Max(minScale, maxWidth / width) : 1;
                if (maxWidth > 0 && width * sx > maxWidth + .01f)
                {
                    var starts = StringInfo.ParseCombiningCharacters(text);
                    int lo = 0, hi = starts.Length - 1;
                    while (lo < hi)
                    {
                        int mid = (lo + hi + 1) / 2;
                        var candidate = text.Substring(0, starts[mid]) + "…";
                        if (g.MeasureString(candidate, font, PointF.Empty, format).Width * sx <= maxWidth) lo = mid;
                        else hi = mid - 1;
                    }
                    text = text.Substring(0, starts[lo]) + "…";
                    width = g.MeasureString(text, font, PointF.Empty, format).Width;
                }
                float ascent = size * face.GetCellAscent(font.Style) / face.GetEmHeight(font.Style);
                float left = align == "right" ? x - width * sx : align == "center" ? x - width * sx / 2 : x;
                var state = g.Save();
                g.TranslateTransform(left, baseline - ascent);
                g.ScaleTransform(sx, 1f);
                g.DrawString(text, font, brush, PointF.Empty, format);
                g.Restore(state);
                return width * sx;
            }
        }
    }
}
