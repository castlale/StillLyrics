using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private bool compactControlsOpen, compactWordTiming;
        private readonly Timer compactLogoTimer = new Timer { Interval = 40 };
        private float compactReveal, compactRevealFrom;
        private double compactRevealStarted;
        private bool CompactControlsMoving { get { return compactReveal != (compactControlsOpen ? 1f : 0f); } }

        private void SetCompactControlsOpen(bool open)
        {
            if (compactControlsOpen == open) return;
            compactControlsOpen = open;
            compactRevealFrom = compactReveal;
            compactRevealStarted = clock.Elapsed.TotalMilliseconds;
            if (!animationsAllowed || notice.Active || !Visible) compactReveal = open ? 1f : 0f;
            ShowTransportButtons();
            Invalidate(true);
        }

        private void AdvanceCompactControls()
        {
            if (!CompactControlsMoving) return;
            float target = compactControlsOpen ? 1 : 0;
            double duration = 180 * Math.Abs(target - compactRevealFrom);
            double t = animationsAllowed && !notice.Active && duration > 0
                ? Math.Min(1, (clock.Elapsed.TotalMilliseconds - compactRevealStarted) / duration) : 1;
            compactReveal = t >= 1 ? target : compactRevealFrom + (target - compactRevealFrom) * (float)(t * t * (3 - 2 * t));
            if (t >= 1) ShowTransportButtons();
            Invalidate(true);
        }

        private void PaintCompactLogo(Graphics g, int x, int y)
        {
            bool playing = track != null && track.Playing;
            double phase = clock.Elapsed.TotalSeconds * (playing ? 5.5 : 2);
            Color green = CompactColor(Color.FromArgb(68, 222, 146), Ink, 3);
            using (var bars = new Pen(Color.FromArgb((int)(255 * (1 - compactReveal)), green), Math.Max(1, Px(3))))
            {
                bars.StartCap = bars.EndCap = LineCap.Round;
                for (int i = -2; i <= 2; i++)
                {
                    float h = Px(7) * (1f - Math.Abs(i) * .19f);
                    if (animationsAllowed)
                        h *= (float)(.72 + (playing ? .28 : .18) * Math.Sin(phase * (1 + .13 * i) + 1.55 * i));
                    float barX = x + i * Px(4) * (1 - .4f * compactReveal);
                    g.DrawLine(bars, barX, y - h, barX, y + h);
                }
            }
        }

        private void ShowTransportButtons()
        {
            transport.Visible = View.ShowTransport && !notice.Active;
            previous.Visible = nextSong.Visible = View.ShowTransport && !notice.Active &&
                (!View.Compact || compactControlsOpen || compactReveal > 0);
        }

        private void AddDockedOutline(GraphicsPath path)
        {
            float shoulder = Px(8), radius = Height * .68f;
            float bend = Height - radius;
            using (var left = new GraphicsPath())
            using (var mirror = new Matrix(-1, 0, 0, 1, Width, 0))
            {
                // Both bends ease out of a straight tangent and share a 45-degree tangent at each midpoint.
                left.AddBezier(0, 0, .45f * shoulder, 0, .60f * shoulder, 0, .80f * shoulder, .20f * shoulder);
                left.AddBezier(.80f * shoulder, .20f * shoulder, shoulder, .40f * shoulder,
                    shoulder, .55f * shoulder, shoulder, shoulder);
                left.AddLine(shoulder, shoulder, shoulder, bend);
                left.AddBezier(shoulder, bend, shoulder, bend + .45f * radius, shoulder, bend + .60f * radius,
                    shoulder + .20f * radius, bend + .80f * radius);
                left.AddBezier(shoulder + .20f * radius, bend + .80f * radius, shoulder + .40f * radius, Height,
                    shoulder + .55f * radius, Height, shoulder + radius, Height);
                path.AddPath(left, false);
                left.Transform(mirror);
                left.Reverse();
                path.AddPath(left, true);
            }
        }

        private void PaintCompact(Graphics g)
        {
            if (View.ShowCover && coverImage != null)
            {
                Rectangle r = CoverBounds;
                int d = Px(6);
                using (var mask = new GraphicsPath())
                {
                    mask.AddArc(r.Left, r.Top, d, d, 180, 90);
                    mask.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                    mask.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                    mask.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                    mask.CloseFigure();
                    var clip = g.Save();
                    g.SetClip(mask, CombineMode.Intersect);
                    g.DrawImage(coverImage, r);
                    g.Restore(clip);
                }
            }

            string text = lastLine ?? message;
            RectangleF box = TextColumn;
            var textClip = g.Save();
            g.SetClip(box, CombineMode.Intersect);
            using (var format = new StringFormat(StringFormatFlags.NoWrap))
            {
                format.LineAlignment = StringAlignment.Center;
                format.Alignment = View.CenterText ? StringAlignment.Center : StringAlignment.Near;
                format.Trimming = StringTrimming.EllipsisCharacter;
                var outgoing = lineTransition.Outgoing;
                float progress = outgoing != null && animationsAllowed ? lineTransition.Progress(clock.Elapsed.TotalMilliseconds) : 1f;
                if (progress < 1)
                {
                    float travel = Math.Min(box.Height, lyricFont.GetHeight(g) + Px(3));
                    var oldBox = box;
                    oldBox.Y -= travel * progress;
                    DrawLyricPage(g, format, oldBox, outgoingLayout, outgoingRow, outgoing.Text, 1 - progress,
                        View.Karaoke && outgoing.Words.Count > 0, lineTransition.OldHighlight);
                    box.Y += travel * (1 - progress);
                }
                DrawCurrentPage(g, format, box, text, progress, compactWordTiming);
            }
            g.Restore(textClip);
        }

        private Color CompactColor(Color preferred, Color foreground, double minimumContrast)
        {
            var lens = ActiveLens;
            double background = CoverColors.Luminance(lens == null ? BackColor : lens.WorstTextBackground) + .05;
            for (int step = 0; step < 16; step++)
            {
                int keep = 16 - step;
                Color candidate = Color.FromArgb((preferred.R * keep + foreground.R * step) / 16,
                    (preferred.G * keep + foreground.G * step) / 16, (preferred.B * keep + foreground.B * step) / 16);
                double level = CoverColors.Luminance(candidate) + .05;
                if (Math.Max(background, level) / Math.Min(background, level) >= minimumContrast) return candidate;
            }
            return foreground;
        }

        private void DrawCompactLine(Graphics g, RectangleF box, StringFormat format, string text, Font font, float opacity, bool timed, int highlight)
        {
            if (opacity <= 0 || string.IsNullOrEmpty(text)) return;
            int alpha = (int)Math.Round(255 * opacity);
            Color foreground = Ink;
            Color baseColor = timed ? CompactColor(Color.Gray, foreground, 4.5) : foreground;
            var lens = ActiveLens;
            if (lens != null && lens.OutlineInk)
            {
                var halo = foreground == Color.Black ? Color.White : Color.Black;
                using (var brush = new SolidBrush(Color.FromArgb(alpha, halo)))
                {
                    int radius = Math.Max(1, Px(1));
                    foreach (var direction in HaloOffsets)
                    {
                        var outline = box;
                        outline.Offset(radius * direction.X, radius * direction.Y);
                        g.DrawString(text, font, brush, outline, format);
                    }
                }
            }
            using (var ink = new SolidBrush(Color.FromArgb(alpha, baseColor)))
                g.DrawString(text, font, ink, box, format);
            if (!timed || highlight <= 0) return;
            format.SetMeasurableCharacterRanges(new[] { new CharacterRange(0, Math.Min(highlight, text.Length)) });
            using (var sung = g.MeasureCharacterRanges(text, font, box, format)[0])
            using (var ink = new SolidBrush(Color.FromArgb(alpha, foreground)))
            {
                var clip = g.Save();
                g.SetClip(sung, CombineMode.Intersect);
                // Mid-tone covers leave little contrast difference between the two readable shades.
                if (Math.Abs(foreground.R - baseColor.R) < 48)
                {
                    using (var underlined = new Font(font, font.Style | FontStyle.Underline))
                        g.DrawString(text, underlined, ink, box, format);
                }
                else g.DrawString(text, font, ink, box, format);
                g.Restore(clip);
            }
        }
        private static readonly Point[] HaloOffsets = { new Point(-1, 0), new Point(1, 0), new Point(0, -1), new Point(0, 1) };
    }
}
