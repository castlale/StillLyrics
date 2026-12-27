using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace StillLyrics
{
    // The report's reading column scrolls independently of the preview and export controls.
    internal sealed class ReportReading : Control
    {
        private static readonly Color Gold = Color.FromArgb(255, 208, 146);
        private static readonly Color Ivory = Color.FromArgb(255, 244, 228);
        private static readonly Color Pale = Color.FromArgb(219, 229, 242);
        private static readonly Color Dim = Color.FromArgb(183, 198, 217);
        private static readonly Color Hair = Color.FromArgb(39, 55, 75);
        private static readonly Color ScrollInk = Color.FromArgb(52, 80, 107);

        private sealed class Line
        {
            internal string Text;
            internal Font Font;
            internal Color Ink;
            internal float X, Y;
        }

        // Real button children retain native Tab, Enter, Space and screen-reader actions.
        private sealed class Disclosure : Button
        {
            internal bool Open;
            internal int DocumentTop;
            private bool over;
            internal Disclosure()
            {
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                Cursor = Cursors.Hand;
                AccessibleDescription = "已收起，按空格展开";
                SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }
            protected override bool IsInputKey(Keys keyData) { return IsScrollKey(keyData) || base.IsInputKey(keyData); }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                float u = e.Graphics.DpiX / 96f;
                var g = e.Graphics;
                g.Clear(Parent.BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float y = 13 * u;
                using (var ink = new SolidBrush(over || Focused ? Gold : Dim))
                {
                    g.FillPolygon(ink, Open ?
                        new[] { new PointF(0, y - 3*u), new PointF(8*u, y - 3*u), new PointF(4*u, y + 4*u) } :
                        new[] { new PointF(0, y - 4*u), new PointF(7*u, y), new PointF(0, y + 4*u) });
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.TextContrast = 0;
                    using (var fmt = StringFormat.GenericTypographic)
                        g.DrawString(Text, Font, ink, 14*u, y - Font.GetHeight(g) / 2f, fmt);
                }
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle, Gold, BackColor);
            }
        }

        private readonly Disclosure breakdown = new Disclosure { Name = "Breakdown" };
        private readonly Disclosure help = new Disclosure { Name = "Help", Text = "这些数字怎么算？" };
        private readonly List<Line> lines = new List<Line>();
        private readonly List<Font> fonts = new List<Font>();
        private readonly StringFormat format = StringFormat.GenericTypographic;
        private ReportDescription data;
        private string sheet, choice, title;
        private bool dirty = true, dragging;
        private int dragOffset, scroll, maximum;
        private Size windowSize;
        private float scale = 1, x, width, top, em;
        private bool compact;
        private Font body, caption, lead, heading, group, strong, comparisonHeading, columnHeading;
        private Graphics measure;
        private Rectangle thumb;

        internal ReportReading()
        {
            Name = "Reading";
            BackColor = Color.FromArgb(13, 26, 44);
            ForeColor = Ivory;
            DoubleBuffered = ResizeRedraw = TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            AccessibleRole = AccessibleRole.Document;
            AccessibleName = "本机解读";
            format.Trimming = StringTrimming.Character;
            format.FormatFlags |= StringFormatFlags.LineLimit;
            foreach (var button in new[] { breakdown, help })
            {
                button.Visible = false;
                button.Click += (s, e) => Toggle(button, !button.Open);
                button.Enter += (s, e) => Reveal(button);
                button.KeyDown += (s, e) => HandleKey(e);
                Controls.Add(button);
            }
        }

        internal void Display(ReportDescription description, string sheet, string choiceKey, string title)
        {
            bool changed = description != data || this.sheet != sheet || choiceKey != choice || this.title != title;
            data = description;
            this.sheet = sheet;
            choice = choiceKey;
            this.title = title;
            if (!changed) return;
            scroll = 0;
            Text = title;
            AccessibleName = title ?? "本机解读";
            AccessibleDescription = null;
            breakdown.Text = data != null && data.d.Kind == "month" ? "一周里，哪天听得更久？" : "每月听歌时长和艺人变化";
            breakdown.Visible = help.Visible = data != null;
            dirty = true;
            Invalidate();
        }

        internal bool BreakdownOpen { get { return breakdown.Open; } set { Toggle(breakdown, value); } }
        internal bool HelpOpen { get { return help.Open; } set { Toggle(help, value); } }
        internal int ScrollPosition
        {
            get { return scroll; }
            set
            {
                if (dirty && IsHandleCreated)
                    using (var g = CreateGraphics()) Reflow(g);
                int next = Math.Min(maximum, Math.Max(0, value));
                if (next == scroll) return;
                scroll = next;
                PlaceButtons();
                Invalidate();
            }
        }

        private void Toggle(Disclosure button, bool open)
        {
            if (button.Open == open) return;
            button.Open = open;
            button.AccessibleDescription = open ? "已展开，按空格收起" : "已收起，按空格展开";
            dirty = true;
            Invalidate();
        }

        private void Reveal(Disclosure button)
        {
            if (button.DocumentTop < scroll) ScrollPosition = button.DocumentTop;
            if (button.DocumentTop + button.Height > scroll + Height)
                ScrollPosition = button.DocumentTop + button.Height - Height;
        }

        private void PlaceButtons()
        {
            foreach (var button in new[] { breakdown, help })
                button.SetBounds((int)Math.Round(x), button.DocumentTop - scroll, Math.Max(1, (int)width), (int)Math.Ceiling(29.45f * scale));
        }

        private Font Face(float size, bool bold = false, bool serif = false)
        {
            string family = serif ? "Noto Serif SC SemiBold" : "HarmonyOS Sans SC";
            var font = new Font(family, size * scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            if (font.Name != family)
            {
                font.Dispose();
                font = new Font(serif ? "SimSun" : "Microsoft YaHei UI", size * scale,
                    bold || serif ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            }
            fonts.Add(font);
            return font;
        }

        private void ReleaseFonts()
        {
            // Equal Font assignments can leave a button holding its previous instance.
            breakdown.Font = help.Font = null;
            foreach (var font in fonts) font.Dispose();
            fonts.Clear();
        }

        private float Length(string value, Font font)
        {
            return measure.MeasureString(value, font, Int32.MaxValue, format).Width;
        }

        // GDI+ can leave a closing punctuation mark or part of a number on its own line.
        private static int BreakAt(string value, int fit)
        {
            if (fit == 0) return Char.IsSurrogatePair(value, 0) ? 2 : 1;
            if (fit >= value.Length) return value.Length;
            int cut = fit;
            while (cut > 1 && ("，。！？、：；】》）%".IndexOf(value[cut]) >= 0 || "【《（".IndexOf(value[cut - 1]) >= 0))
                --cut;
            bool shortEnding = value.Length - cut <= 2 && cut > 2 && Char.IsWhiteSpace(value[cut - 1]);
            if (shortEnding) --cut;
            if (shortEnding || Char.IsDigit(value[cut]) || value[cut] == '.')
            {
                int start = cut;
                while (start > 0 && (Char.IsDigit(value[start - 1]) || value[start - 1] == '.')) --start;
                if (start > 0) cut = start;
            }
            if (Char.IsSurrogatePair(value, cut - 1)) return cut == 1 ? 2 : cut - 1;
            return cut;
        }

        // Measure at the same DPI and with the same typographic metrics used for painting.
        // Cache only line positions, never a bitmap the height of a long list of tied tracks.
        private float Block(string value, Font font, Color ink, float line, float left, float available, float y)
        {
            float h = font.GetHeight(measure);
            while (!String.IsNullOrEmpty(value))
            {
                int fit, count;
                measure.MeasureString(value, font, new SizeF(Math.Max(1, available), h * 1.5f), format, out fit, out count);
                fit = BreakAt(value, fit);
                lines.Add(new Line { X = left, Y = y + (line - h) / 2f, Font = font, Ink = ink, Text = value.Substring(0, fit).TrimEnd() });
                value = value.Substring(fit).TrimStart();
                y += line;
            }
            return y;
        }

        private void Paragraph(string value, Font font, Color ink, float lineHeight, float gap = 0)
        {
            top = Block(value, font, ink, lineHeight * scale, x, width, top) + gap * scale;
        }

        private void Rule()
        {
            lines.Add(new Line { Y = top, Ink = Hair });
            top += scale;
        }

        private void Pair(string label, string number, Font font, Color ink, float lineHeight)
        {
            float num = Math.Min(width * .56f, Length(number, font) + 2 * scale);
            float line = lineHeight * scale;
            float first = Block(label, font, ink, line, x, width - num - 5 * scale, top);
            top = Math.Max(first, Block(number, font, Gold, line, x + width - num, num, top));
        }

        private void TableRow(string[] row, bool header, bool comparison)
        {
            top += 5 * scale;
            float end = top;
            float[] columns = comparison ? new[] { 0f, 1f/3, 2f/3, 1f } : new[] { 0f, .19f, .55f, 1f };
            Font font = comparison && header ? columnHeading : caption;
            for (int i = 0; i < 3; i++)
                end = Math.Max(end, Block(row[i], font, header ? Gold : comparison ? Pale : Dim,
                    font.Size * (comparison ? 1.75f : 1.65f), x + width * columns[i], width * (columns[i+1] - columns[i]) - 4 * scale, top));
            top = end + 5 * scale;
            Rule();
        }

        private void Comparison()
        {
            var text = new List<string>();
            data.Compare(text);
            top += 18 * scale;
            Paragraph(text[1], comparisonHeading, Pale, 1.75f * 1.05f * em, 8);
            if (data.d.Previous != null)
            {
                var a = data.d.Previous.Prior;
                var b = data.d.Previous.Current;
                Func<ReportDescription.Slice, string> range = r => r.Start.Replace('-', '.') + " – " + ReportDescription.Short(r.End);
                TableRow(new[] { "统计区间", range(a), range(b) }, true, true);
                TableRow(new[] { "听歌时长", ReportDescription.Duration(a.TotalMs), ReportDescription.Duration(b.TotalMs) }, false, true);
                TableRow(new[] { "播放次数", ReportDescription.CountText(a.PlayCount) + " 次", ReportDescription.CountText(b.PlayCount) + " 次" }, false, true);
                TableRow(new[] { "每次平均", ReportDescription.PerPlay(a), ReportDescription.PerPlay(b) }, false, true);
                TableRow(new[] { "不同歌曲", ReportDescription.CountText(a.SongCount) + " 首", ReportDescription.CountText(b.SongCount) + " 首" }, false, true);
                TableRow(new[] { "有记录的天数", a.Days + " 天", b.Days + " 天" }, false, true);
                top += 10 * scale;
                Paragraph(text[text.Count - 2], body, Pale, 1.75f * em, 9);
            }
            Paragraph(text.Last(), caption, Dim, 20.8f);
        }
        private void Findings()
        {
            var text = new List<string>();
            data.Findings(text, sheet == "story");
            bool isTitle = false;
            for (int i = 0; i < text.Count; i++)
            {
                string value = text[i];
                if (value.Length == 0) { isTitle = true; continue; }
                if (isTitle)
                {
                    top += 16 * scale;
                    int split = data.d.Kind == "quarter" ? value.IndexOf('　') : -1;
                    Paragraph(split < 0 ? value : value.Substring(0, split), strong, Gold, em * 1.7f, 6);
                    if (split >= 0) Paragraph(value.Substring(split + 1), body, Pale, em * 1.7f, 9);
                    isTitle = false;
                }
                else if (data.d.Kind == "quarter" || value.StartsWith("占比按本月", StringComparison.Ordinal))
                    Paragraph(value, caption, Dim, 20.8f);
                else if (data.d.Kind == "month" && value.IndexOf('　') > 0 &&
                    (value.StartsWith("两期都听过　", StringComparison.Ordinal) || value.StartsWith("此前听过，", StringComparison.Ordinal) ||
                     value.StartsWith("记录中首次出现　", StringComparison.Ordinal)))
                {
                    string[] pair = value.Split(new[] { '　' }, 2);
                    string[] detail = pair[1].Split(new[] { '，' }, 2);
                    Rule();
                    top += 8 * scale;
                    Pair(pair[0], detail[0], group, Pale, 23.8f);
                    if (detail.Length == 2)
                    {
                        top += 3 * scale;
                        Paragraph(detail[1], caption, Dim, 20.8f);
                    }
                    top += 8 * scale;
                }
                else Paragraph(value, body, Pale, em * 1.7f, i + 1 < text.Count && text[i+1].Length > 0 ? 9 : 0);
            }
        }

        private void Leaders()
        {
            top += (compact ? 12 : 22) * scale;
            Rule();
            foreach (var rows in data.Leaders.GroupBy(row => row[0]))
            {
                top += (compact ? 7 : 13) * scale;
                Pair(rows.Key, rows.First()[3], caption, Dim, 20.8f);
                foreach (string[] row in rows)
                {
                    top += 4 * scale;
                    float line = em * 1.45f * scale;
                    float end = Block(row[1], body, Ivory, line, x, width, top);
                    if (!String.IsNullOrEmpty(row[2]))
                    {
                        float after = Length(lines.Last().Text, body) + 9 * scale;
                        if (after + Length(row[2], caption) > width) after = 0;
                        end = Block(row[2], caption, Dim, line, x + after, width - after, after == 0 ? end : end - line);
                    }
                    top = end;
                }
                top += (compact ? 7 : 13) * scale;
                Rule();
            }
            top += (compact ? 12 : 14) * scale;
        }

        private void Compose(float titleSize)
        {
            lines.Clear();
            Paragraph(title, heading, Ivory, titleSize * 1.4f, 8);
            Paragraph(data.Coverage, caption, Dim, 20.8f, 18);
            var text = new List<string>();
            if (sheet == "story") data.Story(text, choice);
            else if (sheet == "review") data.Review(text);
            else data.Insights(text);
            for (int i = 0; i < text.Count; i++)
            {
                bool gold = i == 0 && sheet != "review";
                Paragraph(text[i], gold ? lead : body, gold ? Gold : Pale, (gold ? 1.04f : 1f) * em * 1.75f, 9);
            }
            top -= 9 * scale; // Adjacent paragraph margins collapse into the next section's spacing.
            if (sheet == "insights") Comparison();
            if (sheet != "review") Findings();
            Leaders();
            breakdown.DocumentTop = (int)Math.Round(top);
            top += 29.45f * scale;
            if (breakdown.Open)
            {
                top += 3 * scale;
                TableRow(data.BreakdownHeaders, true, false);
                foreach (var row in data.Breakdown) TableRow(row, false, false);
                top += 10 * scale;
                Paragraph(data.Basis, caption, Dim, 21.45f, 9);
            }
            help.DocumentTop = (int)Math.Round(top);
            top += 29.45f * scale;
            if (help.Open)
                foreach (string p in ReportDescription.Help.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries))
                    Paragraph(p, caption, Dim, 21.45f, 9);
            top += 20 * scale;
        }

        private void Reflow(Graphics g)
        {
            var window = FindForm();
            Size available = window == null ? ClientSize : window.ClientSize;
            if (!dirty && windowSize == available && scale == g.DpiX / 96f) return;
            windowSize = available;
            scale = g.DpiX / 96f;
            if (data == null || Width <= 0 || Height <= 0)
            {
                lines.Clear();
                scroll = maximum = 0;
                return;
            }
            float vw = available.Width / scale, vh = available.Height / scale;
            compact = vh <= 865;
            em = vw <= 800 ? 14 : 15;
            float titleSize = Math.Max(23, Math.Min(32, vw * .0255f));
            x = (vw <= 800 ? 18 : Math.Min(48, vw * .034f)) * scale;
            width = Math.Max(1, Width - 2*x - 15*scale);
            float inset = (compact ? 16 : Math.Min(48, vh * .04f)) * scale;
            top = inset;
            if (body == null || body.Size != em * scale || caption.Size != 13 * scale || heading.Size != titleSize * scale)
            {
                ReleaseFonts();
                body = Face(em);
                caption = Face(13);
                heading = Face(titleSize, false, true);
                lead = Face(em * 1.04f);
                group = Face(14);
                strong = Face(em, true);
                columnHeading = Face(12);
                comparisonHeading = Face(1.05f * em, true);
                breakdown.Font = help.Font = caption;
            }
            measure = g;
            Compose(titleSize);
            if (top <= Height)
            {
                width += 15 * scale;
                top = inset;
                Compose(titleSize);
            }
            measure = null;
            maximum = Math.Max(0, (int)Math.Ceiling(top) - Height);
            scroll = Math.Min(scroll, maximum);
            PlaceButtons();
            AccessibleDescription = String.Join(Environment.NewLine, lines.Where(l => l.Text != null).Select(l => l.Text));
            dirty = false;
        }

        protected override void OnResize(EventArgs e)
        {
            dirty = true;
            base.OnResize(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.TextContrast = 0;
            Reflow(g);
            foreach (var line in lines)
            {
                float y = line.Y - scroll;
                if (y > Height) break;
                if (y < -60 * scale) continue;
                using (var brush = new SolidBrush(line.Ink))
                {
                    if (line.Text == null) g.FillRectangle(brush, x, (int)Math.Round(y), width, Math.Max(1, (int)scale));
                    else g.DrawString(line.Text, line.Font, brush, line.X, y, format);
                }
            }
            if (maximum > 0) DrawScrollBar(g);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,
                new Rectangle(0, 0, Width, Height), Gold, BackColor);
        }

        private int Arrow { get { return Math.Max(1, (int)(15 * scale)); } }
        private int Travel { get { return Math.Max(1, Height - 2 * Arrow - thumb.Height); } }

        private void DrawScrollBar(Graphics g)
        {
            int track = Math.Max(1, Height - 2 * Arrow);
            int length = Math.Min(track, Math.Max(2*Arrow, (int)((long)Height * track / (Height + maximum))));
            int w = Math.Max(2, (int)(9 * scale));
            int left = Width - (Arrow+w)/2;
            thumb = new Rectangle(left, Arrow, w, length);
            thumb.Y += (int)((long)scroll * Travel / maximum);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var ink = new SolidBrush(dragging ? Dim : ScrollInk))
            {
                g.FillRectangle(ink, left, thumb.Y + w/2f, w, Math.Max(0, length-w));
                g.FillEllipse(ink, left, thumb.Y, w, w);
                g.FillEllipse(ink, left, thumb.Bottom-w, w, w);
                foreach (int dir in new[] { -1, 1 })
                {
                    int center = dir < 0 ? Arrow/2 : Height - Arrow/2;
                    g.FillPolygon(ink, new[] { new Point(left, center-dir*w/3),
                        new Point(left+w, center-dir*w/3), new Point(left+w/2, center+dir*w/3) });
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (e.X < Width - Arrow || maximum == 0) return;
            if (e.Y < Arrow) ScrollPosition -= 3 * Arrow;
            else if (e.Y > Height - Arrow) ScrollPosition += 3 * Arrow;
            else if (e.Y < thumb.Top) ScrollPosition -= Height;
            else if (e.Y > thumb.Bottom) ScrollPosition += Height;
            else
            {
                dragOffset = e.Y - thumb.Top;
                Capture = dragging = true;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
                ScrollPosition = (int)((long)maximum * Math.Max(0, Math.Min(Travel, e.Y - dragOffset - Arrow)) / Travel);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) { dragging = false; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging && e.Button == MouseButtons.Left) Capture = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var amount = SystemInformation.MouseWheelScrollLines;
            ScrollPosition -= (int)Math.Round(e.Delta / 120d * (amount < 0 ? Height : amount * 23 * scale));
            var handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
        }

        private static bool IsScrollKey(Keys keyData)
        {
            return keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Home ||
                keyData == Keys.End || keyData == Keys.PageDown || keyData == Keys.PageUp;
        }

        protected override bool IsInputKey(Keys keyData) { return IsScrollKey(keyData) || base.IsInputKey(keyData); }

        private void HandleKey(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Home: ScrollPosition = 0; break;
                case Keys.End: ScrollPosition = Int32.MaxValue; break;
                case Keys.Up: ScrollPosition -= 2 * Arrow; break;
                case Keys.Down: ScrollPosition += 2 * Arrow; break;
                case Keys.PageUp: ScrollPosition -= Height - Arrow; break;
                case Keys.PageDown: ScrollPosition += Height - Arrow; break;
                default: return;
            }
            e.SuppressKeyPress = true;
        }

        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); HandleKey(e); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { ReleaseFonts(); format.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
