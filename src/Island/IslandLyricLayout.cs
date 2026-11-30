using System;
using System.Drawing;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private Font smallLyricFont;
        private LyricLayout lyricLayout, outgoingLayout;
        private int lyricRow, outgoingRow, fadingRow = -1;
        private long phraseStarted;
        private double previousLyricPosition;
        private const int PhraseFadeMs = 140;

        private bool UpdateLyricLayout(Line current, Line next, double position)
        {
            if (current != null && string.IsNullOrWhiteSpace(current.Text)) current = null;
            bool changed = (lyricLayout == null ? null : lyricLayout.Line) != current;
            if (changed)
            {
                outgoingLayout = lyricLayout;
                outgoingRow = lyricRow;
                fadingRow = -1;
                lyricLayout = null;
                if (current != null)
                {
                    // Stable phrase boundaries even while the transport animation narrows the column.
                    using (var g = CreateGraphics())
                    {
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        lyricLayout = new LyricLayout(g, current, lyricFont, smallLyricFont,
                            TextColumnAt(1).Width, View.Compact ? 1 : 2);
                    }
                }
            }
            if (lyricLayout == null) return changed;
            double start = current == liveLine ? livePosition : current.At;
            // Spotify's on-screen line has no end stamp. Pace it from its first observation.
            double end = current == liveLine ? start + Math.Max(2, current.Text.Length / 6.0) :
                next != null ? next.At : track.Duration;
            int row = lyricLayout.PageAt(position, start, end);
            double delta = position - previousLyricPosition;
            previousLyricPosition = position;
            bool animate = animationsAllowed && View.AnimateLines && track.Playing && Visible &&
                !notice.Active && delta >= 0 && delta < .5;
            if (!animate || clock.ElapsedMilliseconds - phraseStarted >= PhraseFadeMs) fadingRow = -1;
            if (!changed && row != lyricRow && animate && row == lyricRow + lyricLayout.RowsPerPage)
            {
                fadingRow = lyricRow;
                phraseStarted = clock.ElapsedMilliseconds;
            }
            changed |= row != lyricRow;
            lyricRow = row;
            return changed;
        }

        private void DrawCurrentPage(Graphics g, StringFormat format, RectangleF box, string text, float alpha, bool timed)
        {
            bool wholeLine = View.Compact && lyricLayout != null && lyricLayout.SmallWidth <= box.Width;
            float p = fadingRow < 0 || wholeLine ? 1 : Math.Min(1, (clock.ElapsedMilliseconds - phraseStarted) / (float)PhraseFadeMs);
            if (p < 1)
                DrawLyricPage(g, format, box, lyricLayout, fadingRow, text, alpha * (1 - p), timed, lit);
            DrawLyricPage(g, format, box, lyricLayout, lyricRow, text, alpha * p, timed, lit);
        }

        private void DrawLyricPage(Graphics g, StringFormat format, RectangleF box, LyricLayout layout,
            int row, string text, float alpha, bool timed, int highlight)
        {
            if (alpha <= 0) return;
            if (layout == null || layout.Line.Text != text || (View.Compact && layout.SmallWidth <= box.Width))
            {
                Font font = layout != null && layout.FullWidth > box.Width ? smallLyricFont : lyricFont;
                if (View.Compact) DrawCompactLine(g, box, format, text, font, alpha, timed, highlight);
                else DrawRow(g, format, box, text, font, alpha, highlight);
                return;
            }
            int count = Math.Min(layout.RowsPerPage, layout.Rows.Count - row);
            Font face = layout.Smaller ? smallLyricFont : lyricFont;
            float height = Math.Min(box.Height / count, face.Height + Px(1));
            if (count > 1)
            {
                box.Y += (box.Height - height * count) / 2;
                box.Height = height;
            }
            for (int i = 0; i < count; i++)
            {
                var part = layout.Rows[row + i];
                if (View.Compact) DrawCompactLine(g, box, format, part.Text, face, alpha, timed, highlight - part.Start);
                else DrawRow(g, format, box, part.Text, face, alpha, highlight - part.Start);
                box.Y += height;
            }
        }
    }
}
