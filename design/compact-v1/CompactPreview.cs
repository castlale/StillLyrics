using System;
using System.Drawing;
using System.Windows.Forms;

namespace StillLyrics
{
    // Opt-in local design review. The ordinary build does not include this file.
    internal sealed partial class Island
    {
        private Region stationaryRegion;
        private int slidePixels;
        private Line secondVoice;
        private int secondHighlight, voiceRow;
        private LyricLayout voiceLayout;
        private Font firstFace, secondFace;

        internal static int SlideDuration(double start, double target)
        {
            return (int)Math.Ceiling(Math.Sqrt(Math.Abs(target - start)) * (target == 0 ? 160 : 200));
        }

        internal static double SlideEase(double t, double target)
        {
            // Accelerate across the edge on exit. Brake to rest on return, without overshoot.
            return target == 0 ? t * t * (2 - t) : 1 - (1 - t) * (1 - t) * (1 - t);
        }

        private void ApplySlide()
        {
            if (Region == null) return;
            int travel = (int)Math.Round(Height * (1 - (revealDeadline == 0 ? fadeLevel : 0)));
            if (travel == slidePixels) return;
            if (stationaryRegion == null) stationaryRegion = Region.Clone();
            slidePixels = travel;
            // Keep window, desktop sampling and hover test stationary, including on stacked monitors.
            // Only the translated visible part and its child controls live below this screen edge.
            var displayed = stationaryRegion.Clone();
            displayed.Translate(0, -travel);
            displayed.Intersect(ClientRectangle);
            Region = displayed;
            previous.Top = nextSong.Top = transport.Top = -travel;
            if (travel == 0)
            {
                stationaryRegion.Dispose();
                stationaryRegion = null;
            }
            SyncEdge();
            Invalidate(true);
            OnFadeSample();
        }

        private void ResetSlide()
        {
            if (stationaryRegion != null)
            {
                Region = stationaryRegion;
                stationaryRegion = null;
            }
            slidePixels = 0;
            ReleasePreview();
        }

        private void ReleasePreview()
        {
            if (stationaryRegion != null) { stationaryRegion.Dispose(); stationaryRegion = null; }
            if (firstFace != null) { firstFace.Dispose(); firstFace = null; }
            if (secondFace != null) { secondFace.Dispose(); secondFace = null; }
            voiceLayout = null;
        }

        private bool UpdateSecondary(Line current, double position)
        {
            var other = !UsingLive && lyrics != null && !View.InfoOnly && current != null
                ? lyrics.SecondVoice(position) : null;
            if (other == current) other = null;
            int highlight = other == null || !View.Karaoke ? 0 : other.Highlight(position);
            bool changed = other != secondVoice || secondHighlight != highlight;
            if (other != secondVoice) voiceLayout = null;
            secondVoice = other;
            secondHighlight = highlight;
            if (other == null) return changed;
            if (voiceLayout == null)
            {
                EnsureFaces();
                using (var g = CreateGraphics())
                    voiceLayout = new LyricLayout(g, other, secondFace, secondFace, TextColumnAt(1).Width, 1);
            }
            int row = voiceLayout.PageAt(position, other.At, other.Until);
            changed |= voiceRow != row;
            voiceRow = row;
            return changed;
        }

        private void EnsureFaces()
        {
            if (firstFace != null) return;
            float size = Math.Min(lyricFont.Size, TextColumn.Height * .365f);
            firstFace = new Font(lyricFont.FontFamily, size, LyricStyle, GraphicsUnit.Pixel);
            secondFace = new Font(lyricFont.FontFamily, size * .94f, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        private bool PaintSecondary(Graphics g, RectangleF box, StringFormat format, string text)
        {
            if (secondVoice == null && string.IsNullOrWhiteSpace(lastSecondary)) return false;
            EnsureFaces();
            var top = box;
            top.Height = (float)Math.Ceiling(box.Height * .51);
            var bottom = new RectangleF(box.Left, top.Bottom, box.Width, box.Height - top.Height);
            int firstLit = lit;
            if (lyricLayout != null && lyricLayout.SmallWidth > box.Width && lyricRow < lyricLayout.Rows.Count)
            {
                var part = lyricLayout.Rows[lyricRow];
                text = part.Text;
                firstLit -= part.Start;
            }
            var outgoing = lineTransition.Outgoing;
            float progress = outgoing == null || !animationsAllowed ? 1 :
                lineTransition.Progress(clock.Elapsed.TotalMilliseconds);
            bool promote = progress < 1 && lineTransition.PromotePreview;
            if (progress < 1)
            {
                float distance = promote ? top.Height : Px(5);
                var oldTop = top;
                var oldBottom = bottom;
                oldTop.Y -= distance * progress;
                oldBottom.Y -= distance * progress;
                DrawCompactLine(g, oldTop, format, outgoing.Text, firstFace, 1 - progress,
                    View.Karaoke && outgoing.Words.Count != 0, lineTransition.OldHighlight);
                if (!promote)
                    DrawCompactLine(g, oldBottom, format, lineTransition.OldSecondary, secondFace, .84f * (1 - progress), false, 0);
                top.Y += distance * (1 - progress);
                bottom.Y += distance * (1 - progress);
            }
            DrawCompactLine(g, top, format, text, firstFace, promote ? .84f + .16f * progress : progress, compactWordTiming, firstLit);
            if (secondVoice != null && voiceLayout != null && voiceRow < voiceLayout.Rows.Count)
            {
                var part = voiceLayout.Rows[voiceRow];
                DrawCompactLine(g, bottom, format, part.Text, secondFace, progress,
                    View.Karaoke && secondVoice.Words.Count > 0, secondHighlight - part.Start);
            }
            else DrawCompactLine(g, bottom, format, lastSecondary, secondFace, .84f * progress, false, 0);
            return true;
        }
    }
}
