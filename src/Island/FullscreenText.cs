using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private sealed partial class FullscreenLyrics
        {
            private float unit;
            private Rectangle cover, verses, footer;
            private Font face, small;
            private readonly LyricLayout[] layouts = new LyricLayout[7];
            private LyricLayout translated, outgoingTranslation;
            private int page, translationPage, outgoingPage, outgoingTranslationPage;

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                if (exit == null) return;
                UpdateTurntable();
                if (WindowState == FormWindowState.Minimized || ClientSize.IsEmpty) return;
                int w = ClientSize.Width, h = ClientSize.Height;
                bool portrait = w < h * 1.1f;
                unit = portrait ? Math.Min(w / 760f, h / 1080f) : Math.Min(w / 1400f, h / 860f);
                int center = w / 2;
                if (portrait)
                {
                    cover = new Rectangle(center - U(328), U(116), U(174), U(174));
                    footer = new Rectangle(center - U(48), U(98), U(376), U(214));
                    verses = Rectangle.FromLTRB(cover.Left, U(370), footer.Right, h - U(42));
                }
                else
                {
                    cover = new Rectangle(center - U(670), h / 2 - U(315), U(402), U(402));
                    footer = new Rectangle(cover.Left, cover.Bottom + U(44), U(456), U(190));
                    verses = new Rectangle(center + U(14), h / 2 - U(371),
                        Math.Min(U(680), w - center - U(60)), U(742));
                }
                exit.SetBounds(w - U(77), U(26), U(47), U(47));
                int x = footer.Left + footer.Width / 2, y = footer.Bottom - U(26);
                previous.SetBounds(x - U(96), y - U(23), U(46), U(46));
                nextSong.SetBounds(x + U(50), y - U(23), U(46), U(46));
                toggle.SetBounds(x - U(26), y - U(26), U(52), U(52));
                ReleaseArtwork();
                ResetLayout();
            }

            private int U(float n) { return Math.Max(1, (int)Math.Round(n * unit)); }

            private void ResetLayout()
            {
                Array.Clear(layouts, 0, layouts.Length);
                translated = null;
                page = translationPage = 0;
                if (face != null) { face.Dispose(); face = null; }
                if (small != null) { small.Dispose(); small = null; }
            }

            private bool PageChanged()
            {
                var layout = layouts[3];
                if (layout == null || rows[3] == null) return false;
                int first = layout.PageAt(position, start, end);
                int translatedFirst = translated == null ? 0 : translated.PageAt(position, start, end);
                if (first == page && translatedFirst == translationPage) return false;
                page = first;
                translationPage = translatedFirst;
                return true;
            }

            private void MeasureVerses(Graphics g)
            {
                if (face != null) return;
                face = new Font(island.View.Family, U(41), island.LyricStyle, GraphicsUnit.Pixel);
                small = new Font(island.View.Family, U(23), FontStyle.Regular, GraphicsUnit.Pixel);
                for (int i = 0; i < rows.Length; i++)
                {
                    var line = rows[i];
                    if (i == 3 && (line == null || string.IsNullOrWhiteSpace(line.Text)))
                        line = new Line { Text = status == "♪" ? "•  •  •" : status ?? "" };
                    if (line != null)
                        layouts[i] = new LyricLayout(g, line, face, face, verses.Width, 3);
                }
                if (!string.IsNullOrWhiteSpace(subtitle))
                    translated = new LyricLayout(g, new Line { Text = subtitle }, small, small, verses.Width, 2);
                PageChanged();
            }

            // Both translations occupy their share of the gap while two lines exchange places.
            // Keep the last visible page of a long lyric until it leaves the focus position.
            private void DrawVerses(Graphics g)
            {
                MeasureVerses(g);
                var saved = g.Save();
                g.SetClip(verses, CombineMode.Intersect);
                float progress = ScrollProgress, gap = U(51);
                float lineHeight = face.GetHeight(g), translationHeight = small.GetHeight(g);
                var heights = new float[7];
                var scales = new float[7];
                for (int i = 0; i < 7; i++)
                {
                    if (layouts[i] == null) continue;
                    float focus = i == 3 ? progress : i == 2 ? 1 - progress : 0;
                    scales[i] = .82f + .18f * focus;
                    int count = layouts[i].Rows.Count - FirstRow(i);
                    heights[i] = Math.Min(count, 3) * lineHeight * scales[i];
                }
                float before = TranslationHeight(outgoingTranslation, outgoingTranslationPage, translationHeight) * (1 - progress);
                float after = TranslationHeight(translated, translationPage, translationHeight) * progress;
                heights[2] += before;
                heights[3] += after;
                float middle = verses.Top + verses.Height * .5f;
                float y = middle - heights[3] / 2 + (1 - progress) * (gap + (heights[3] + heights[2]) / 2);
                for (int i = 2; i >= 0; i--) y -= heights[i] + gap;
                using (var format = new StringFormat(StringFormatFlags.NoWrap) {
                    LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                {
                    for (int i = 0; i < 7; i++)
                    {
                        var layout = layouts[i];
                        if (layout != null && y + heights[i] > verses.Top && y < verses.Bottom)
                        {
                            float distance = Math.Abs(i - 2 - progress);
                            float opacity = distance < 1 ? 1 - .39f * distance :
                                Math.Max(0, .61f - .205f * (distance - 1));
                            float h = lineHeight * scales[i];
                            int first = FirstRow(i);
                            int last = Math.Min(first + 3, layout.Rows.Count);
                            for (int j = first; j < last; j++)
                            {
                                float top = y + (j - first) * h;
                                var part = layout.Rows[j];
                                DrawRow(g, face, format, part.Text, top, h, scales[i], opacity,
                                    i == 3 && timed ? Math.Max(0, highlight - part.Start) : -1);
                            }
                            float space = i == 3 ? after : i == 2 ? before : 0;
                            if (space > 0)
                            {
                                var translation = i == 3 ? translated : outgoingTranslation;
                                int from = i == 3 ? translationPage : outgoingTranslationPage;
                                float top = y + (last - first) * h;
                                var clip = g.Save();
                                g.SetClip(new RectangleF(verses.Left, top, verses.Width, space), CombineMode.Intersect);
                                for (int j = 0; j < Math.Min(2, translation.Rows.Count - from); j++)
                                    DrawRow(g, small, format, translation.Rows[from + j].Text, top + U(6) + translationHeight * j,
                                        translationHeight, 1, .76f * (i == 3 ? progress : 1 - progress), -1);
                                g.Restore(clip);
                            }
                        }
                        y += heights[i] + gap;
                    }
                }
                g.Restore(saved);
            }

            private int FirstRow(int i)
            {
                if (i == 3) return page;
                return i == 2 && scrolling ? Math.Min(outgoingPage, layouts[i].Rows.Count - 1) : 0;
            }

            private float TranslationHeight(LyricLayout layout, int from, float height)
            {
                return layout == null ? 0 : U(6) + height * Math.Min(2, layout.Rows.Count - from);
            }

            private void DrawRow(Graphics g, Font font, StringFormat format, string text, float y,
                float height, float scale, float opacity, int sung)
            {
                float center = y + height * .5f;
                float edge = Math.Min(center - verses.Top, verses.Bottom - center);
                if (edge <= 0 || text.Length == 0) return;
                int alpha = (int)(255 * opacity * Math.Min(1, edge / U(72)));
                var saved = g.Save();
                g.TranslateTransform(verses.Left, y);
                g.ScaleTransform(scale, scale);
                var box = new RectangleF(0, 0, verses.Width / scale, height / scale);
                bool partial = sung >= 0 && sung < text.Length;
                using (var ink = new SolidBrush(Color.FromArgb(partial ? (int)(alpha * .68f) : alpha, Color.White)))
                    g.DrawString(text, font, ink, box, format);
                if (partial && sung > 0)
                {
                    format.SetMeasurableCharacterRanges(new[] { new CharacterRange(0, sung) });
                    using (var prefix = g.MeasureCharacterRanges(text, font, box, format)[0])
                    using (var ink = new SolidBrush(Color.FromArgb(alpha, Color.White)))
                    {
                        g.SetClip(prefix, CombineMode.Intersect);
                        g.DrawString(text, font, ink, box, format);
                    }
                }
                g.Restore(saved);
            }
        }
    }
}
