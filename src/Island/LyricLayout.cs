using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace StillLyrics
{
    // Keep offsets in the original line so word timing survives wrapping and font changes.
    internal sealed class LyricLayout
    {
        internal sealed class Row
        {
            public int Start;
            public string Text;
        }

        internal readonly Line Line;
        internal readonly int RowsPerPage;
        internal readonly List<Row> Rows = new List<Row>();
        internal readonly bool Smaller;
        internal readonly float FullWidth, SmallWidth;
        private readonly int[] elements;

        internal LyricLayout(Graphics g, Line line, Font font, Font small, int width, int rowsPerPage)
        {
            Line = line;
            RowsPerPage = rowsPerPage;
            string text = line.Text;
            FullWidth = g.MeasureString(text, font).Width;
            SmallWidth = FullWidth <= width ? FullWidth : g.MeasureString(text, small).Width;
            Smaller = FullWidth > width && SmallWidth <= width;
            if (FullWidth <= width || Smaller)
            {
                Rows.Add(new Row { Text = text });
                return;
            }
            elements = StringInfo.ParseCombiningCharacters(text);
            for (int first = 0; first < elements.Length; )
            {
                int start = elements[first];
                int low = first + 1, high = elements.Length;
                while (low < high)
                {
                    int mid = low + (high - low + 1) / 2;
                    string part = text.Substring(start, Offset(mid) - start);
                    if (g.MeasureString(part, font).Width <= width) low = mid;
                    else high = mid - 1;
                }
                int end = low;
                if (end < elements.Length)
                {
                    int boundary = -1;
                    for (int i = end; i > first; i--)
                    {
                        char left = text[Offset(i) - 1], right = text[Offset(i)];
                        if ("，。！？；：、,.!?;:…".IndexOf(left) >= 0 && i - first >= (end - first) / 2)
                        { boundary = i; break; }
                        if (boundary < 0 && (char.IsWhiteSpace(right) || char.IsWhiteSpace(left) ||
                            (left >= 0x3000 || right >= 0x3000) && !char.IsPunctuation(right)))
                            boundary = i;
                    }
                    if (boundary > first) end = boundary;
                }
                Rows.Add(new Row { Start = start, Text = text.Substring(start, Offset(end) - start).TrimEnd() });
                first = end;
                while (first < elements.Length && char.IsWhiteSpace(text[elements[first]])) first++;
            }
        }

        private int Offset(int index) { return index < elements.Length ? elements[index] : Line.Text.Length; }

        internal int PageAt(double position, double start, double end)
        {
            if (Rows.Count <= RowsPerPage) return 0;
            int from = 0, to = 0;
            foreach (var word in Line.Words)
            {
                if (word.Start > position)
                {
                    end = word.Start;
                    break;
                }
                from = to;
                to = word.EndIndex;
                start = word.Start;
            }
            double fraction = end > start ? Math.Max(0, Math.Min(1, (position - start) / (end - start))) : 0;
            int index;
            if (Line.Words.Count == 0)
                index = elements[Math.Min(elements.Length - 1, (int)(fraction * elements.Length))];
            else if (position < Line.Words[0].Start)
                index = 0;
            else
                index = from + Math.Min(Math.Max(0, to - from - 1), (int)(fraction * (to - from)));
            // Spaces at a word boundary belong to the upcoming lyric.
            int limit = Line.Words.Count == 0 ? Line.Text.Length : to;
            while (index + 1 < limit && char.IsWhiteSpace(Line.Text[index])) index++;
            int row = 0;
            while (row + RowsPerPage < Rows.Count && Rows[row + RowsPerPage].Start <= index) row += RowsPerPage;
            return row;
        }
    }
}
