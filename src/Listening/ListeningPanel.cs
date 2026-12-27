using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class ListeningWindow
    {
        private static readonly Color Paper = Color.FromArgb(13, 26, 44), Header = Color.FromArgb(10, 23, 41),
            Ink = Color.FromArgb(255, 244, 228), Gold = Color.FromArgb(255, 207, 146),
            Dim = Color.FromArgb(180, 195, 215), Rule = Color.FromArgb(39, 54, 74),
            Surface = Color.FromArgb(23, 41, 64), Warning = Color.FromArgb(255, 200, 182);
        private static readonly string Sans = ResolveFont();
        private readonly ContextMenuStrip options = new ContextMenuStrip { Name = "Options",
            Renderer = new OptionsRenderer(), ShowImageMargin = false, BackColor = Surface,
            ForeColor = Ink, AutoSize = true };
        private readonly ToolStripMenuItem record = new ToolStripMenuItem { Name = "Record" };
        private readonly ListeningChart chart = new ListeningChart { Name = "Timeline" };
        private readonly Label state = new Label { Name = "Recording", AutoSize = true, BackColor = Paper };
        private readonly Label status = new Label { Name = "Status", AutoSize = true, Visible = false,
            BackColor = Surface, ForeColor = Ink, TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false };
        private readonly Timer notice = new Timer { Interval = 3600 };
        private readonly ToolTip hints = new ToolTip();
        private readonly PanelButton[] periods = new PanelButton[5], tabs = new PanelButton[3];
        private readonly RankingGrid[] tables = new RankingGrid[3];
        private PanelButton reports, save, reload, more, emptyAction;
        private int period = 4, tab;
        private float scale = 1;
        private int edge, head, foot, divider, frameDivider;
        private int thumbOffset = -1;
        private bool trackHover;
        private Font small, heading, menuFont, brand;

        private static string ResolveFont()
        {
            using (var f = new Font("HarmonyOS Sans SC", 14, GraphicsUnit.Pixel))
                return f.Name == "HarmonyOS Sans SC" ? f.Name : "Microsoft YaHei UI";
        }

        private static int Round(double n) { return (int)Math.Round(n); }
        private int Px(double n) { return Round(n * scale); }
        private static double Clamp(double n, double lo, double hi) { return Math.Max(lo, Math.Min(hi, n)); }

        private static void SetFont(ref Font value, string family, float size, FontStyle style = FontStyle.Regular)
        {
            if (value != null && Math.Abs(value.Size - size) < .01 && value.Style == style) return;
            if (value != null) value.Dispose();
            value = new Font(family, size, style, GraphicsUnit.Pixel);
        }

        private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;

        private sealed class OptionsRenderer : ToolStripRenderer
        {
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (var p = new Pen(Color.FromArgb(99, 116, 138)))
                    e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected) return;
                using (var brush = new SolidBrush(Color.FromArgb(33, 53, 76)))
                    e.Graphics.FillRectangle(brush, 0, 0, e.Item.Width, e.Item.Height);
            }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                using (var pen = new Pen(Color.FromArgb(50, 66, 84)))
                    e.Graphics.DrawLine(pen, 0, e.Item.Height / 2, e.Item.Width, e.Item.Height / 2);
            }
        }

        // Native buttons keep tab stops, keyboard activation and accessibility while
        // the ink, active rule and line icons are painted in the island palette.
        private sealed class PanelButton : Button
        {
            internal bool Active, Compact;
            internal float ScaleFactor;
            internal string Group;
            private Font type;
            private bool hover;
            private string measured;
            private int advance;
            internal int ResizeText(float px, float factor)
            {
                ScaleFactor = factor;
                var previous = type;
                SetFont(ref type, Sans, px, Active ? FontStyle.Bold : FontStyle.Regular);
                if (previous == type && measured == Text) return advance;
                Invalidate();
                // GDI snaps a fractional CSS font size to whole pixels. Reserve
                // its measured advance so that labels remain intact at any DPI.
                measured = Text;
                using (var g = CreateGraphics())
                    advance = TextRenderer.MeasureText(g, Text, type, Size.Empty,
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                return advance;
            }
            internal void Mark(bool active)
            {
                Active = active;
                AccessibleDescription = active ? "当前选择" : "";
                if (type != null) ResizeText(type.Size, ScaleFactor);
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (type == null) return;
                var g = e.Graphics;
                var box = ClientRectangle;
                bool outlined = Group == "Action", nav = Group == "Period", rank = Group == "Tab";
                bool glyph = Group == "Tool" && !(Name == "Reports" && Compact);
                var color = !Enabled ? Color.FromArgb(122, 125, 127) :
                    Name == "Reports" && hover ? Color.FromArgb(255, 228, 192) :
                    Active && rank ? Ink : hover || Active || Name == "Reports" || outlined ? Gold : nav || rank ? Dim : Ink;
                if (outlined)
                {
                    base.OnPaintBackground(e);
                    int d = Math.Max(2, Round(10 * ScaleFactor));
                    using (var path = new GraphicsPath())
                    using (var p = new Pen(Color.FromArgb(141, Gold)))
                    {
                        path.AddArc(0, 0, d, d, 180, 90);
                        path.AddArc(Width - 1 - d, 0, d, d, 270, 90);
                        path.AddArc(Width - 1 - d, Height - 1 - d, d, d, 0, 90);
                        path.AddArc(0, Height - 1 - d, d, d, 90, 90);
                        path.CloseFigure();
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        if (hover)
                            using (var b = new SolidBrush(Color.FromArgb(28, Gold))) g.FillPath(b, path);
                        g.DrawPath(p, path);
                    }
                }
                else g.Clear(BackColor);
                if (nav || rank)
                {
                    int h = Active ? Round((rank ? 3 : 2) * ScaleFactor) : 1;
                    using (var b = new SolidBrush(Active ? Gold : Rule)) g.FillRectangle(b, 0, Height - h, Width, h);
                }
                bool caption = !(Compact && Name == "SaveLandscape") && Name != "Refresh" && Name != "More";
                if (glyph)
                {
                    float size = 17 * ScaleFactor;
                    DrawIcon(g, Name, color, caption ? 0 : (Width - size) / 2, (Height - size) / 2, size);
                    box.X = Round(23 * ScaleFactor);
                    box.Width -= box.X;
                }
                if (caption) TextRenderer.DrawText(g, Text, type, box, color,
                    (TextFlags & ~TextFormatFlags.EndEllipsis) | TextFormatFlags.HorizontalCenter);
                if (Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -2, -3), Gold, BackColor);
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing && type != null) type.Dispose();
                base.Dispose(disposing);
            }
        }

        private static void DrawIcon(Graphics g, string name, Color color, float x, float y, float size)
        {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(x, y);
            g.ScaleTransform(size / 20, size / 20);
            using (var p = new Pen(color, name == "Title" ? 2.25f : name == "More" ? 2.8f : 1.5f))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                switch (name)
                {
                    case "Title":
                        int[] high = { 11, 7, 3, 5, 9, 11 }, low = { 14, 17, 21, 19, 16, 13 };
                        for (int i = 0; i < 6; i++) g.DrawLine(p, 2 + 4 * i, high[i], 2 + 4 * i, low[i]);
                        break;
                    case "Reports":
                        g.DrawRectangle(p, 4, 3, 12, 14);
                        g.DrawPolygon(p, new[] { new Point(8, 7), new Point(13, 10), new Point(8, 13) });
                        break;
                    case "SaveLandscape":
                        g.DrawLine(p, 10, 2, 10, 12);
                        g.DrawLines(p, new[] { new Point(6, 8), new Point(10, 12), new Point(14, 8) });
                        g.DrawLines(p, new[] { new Point(3, 12), new Point(3, 17), new Point(17, 17), new Point(17, 12) });
                        break;
                    case "Refresh":
                        g.DrawArc(p, 3.3f, 3.3f, 13.4f, 13.4f, 18, 324);
                        g.DrawLines(p, new[] { new Point(17, 4), new Point(17, 8), new Point(12, 8) });
                        break;
                    case "More":
                        for (int i = 0; i < 3; i++) g.DrawLine(p, 3 + 6.9f * i, 10, 3.1f + 6.9f * i, 10);
                        break;
                    case "Lock":
                        g.DrawRectangle(p, 4, 8, 12, 10);
                        g.DrawArc(p, 6.5f, 1.5f, 7, 7, 180, 180);
                        g.DrawLine(p, 6.5f, 5, 6.5f, 8);
                        g.DrawLine(p, 13.5f, 5, 13.5f, 8);
                        g.DrawLine(p, 10, 12, 10, 14);
                        break;
                }
            }
            g.Restore(state);
        }

        private static PanelButton Command(string name, string label, string group, EventHandler click)
        {
            var button = new PanelButton { Name = name, Text = label, AccessibleName = label, Group = group,
                FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, UseMnemonic = false,
                BackColor = group == "Tab" ? Paper : group == "Action" ? Color.Transparent : Header, Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = 0;
            button.Click += click;
            return button;
        }

        private void BuildPanel()
        {
            var ranges = new[] { "今天", "近 7 天", "近 30 天", "今年", "全部" };
            for (int i = 0; i < ranges.Length; ++i)
            {
                int index = i;
                periods[i] = Command("Period" + i, ranges[i], "Period", (s, e) => SelectPeriod(index));
                periods[i].Mark(i == period);
                Controls.Add(periods[i]);
            }
            reports = Command("Reports", "听歌报告", "Tool", OpenReports);
            save = Command("SaveLandscape", "保存横图", "Tool", SaveLandscape);
            reload = Command("Refresh", "刷新记录", "Tool", (s, e) => Reload("已重新读取本机记录", true));
            more = Command("More", "更多操作", "Tool", (s, e) =>
            {
                if (options.Visible) { options.Close(); return; }
                options.Show(more, new Point(more.Width - options.GetPreferredSize(Size.Empty).Width, more.Height + Px(5)));
                record.Select();
            });
            more.ContextMenuStrip = options;
            record.Click += ChangeRecording;
            options.Items.Add(record);
            options.Items.Add("导入 Spotify 历史…", null, Import);
            options.Items.Add("统计说明", null, ShowHelp);
            options.Items.Add(new ToolStripSeparator());
            options.Items.Add("清空听歌记录…", null, ClearHistory).ForeColor = Warning;
            hints.SetToolTip(reports, "月报、季报和年报 · 导出图片或短片");
            hints.SetToolTip(save, "保存横版回顾为 PNG，不含歌曲和艺人名称");
            hints.SetToolTip(reload, "重新读取本机记录");
            hints.SetToolTip(more, "更多操作");
            Controls.AddRange(new Control[] { reports, save, reload, more, chart });
            emptyAction = Command("EmptyAction", "", "Action", EmptyAction);
            emptyAction.Visible = false;
            chart.Controls.Add(emptyAction);
            var names = new[] { "Songs", "Artists", "Plays" };
            var titles = new[] { "歌曲榜", "艺人榜", "播放明细" };
            for (int i = 0; i < titles.Length; ++i)
            {
                int index = i;
                tabs[i] = Command("Tab" + i, titles[i], "Tab", (s, e) => SelectTable(index));
                tabs[i].TabStop = i == tab;
                tabs[i].Mark(i == tab);
                tabs[i].AccessibleRole = AccessibleRole.PageTab;
                tabs[i].PreviewKeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right ||
                        e.KeyCode == Keys.Home || e.KeyCode == Keys.End) e.IsInputKey = true;
                };
                tabs[i].KeyDown += (s, e) =>
                {
                    switch (e.KeyCode)
                    {
                        case Keys.Left: SelectTable((index + 2) % 3); break;
                        case Keys.Right: SelectTable((index + 1) % 3); break;
                        case Keys.Home: SelectTable(0); break;
                        case Keys.End: SelectTable(2); break;
                        default: return;
                    }
                    tabs[tab].Focus();
                    e.SuppressKeyPress = true;
                };
                Controls.Add(tabs[i]);
                var grid = new RankingGrid(i) { Name = names[i], AccessibleName = titles[i], Visible = i == tab };
                grid.CellValueNeeded += (s, e) => CellValue(index, e);
                grid.CellToolTipTextNeeded += (s, e) =>
                {
                    if (stats == null || e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= grid.RowCount) return;
                    e.ToolTipText = index == 2 && e.ColumnIndex == 0 && e.RowIndex < stats.Plays.Count
                        ? stats.Plays[e.RowIndex].EndUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                        : Convert.ToString(grid[e.ColumnIndex, e.RowIndex].Value);
                };
                grid.Scroll += (s, e) => Invalidate();
                Controls.Add(grid);
                tables[i] = grid;
            }
            Controls.Add(state);
            Controls.Add(status);
            status.BringToFront();
            notice.Tick += (s, e) => { notice.Stop(); status.Visible = false; };
            SetCommands();
        }

        private void SelectPeriod(int index)
        {
            periods[period].Mark(false);
            period = index;
            periods[period].Mark(true);
            Reload(null, true);
        }

        private void SelectTable(int index)
        {
            if (tab == index) return;
            tables[tab].Visible = tabs[tab].TabStop = false;
            tabs[tab].Mark(false);
            tab = index;
            tabs[tab].Mark(true);
            tables[tab].Visible = tabs[tab].TabStop = true;
            if (tables[tab].RowCount > 0) tables[tab].FirstDisplayedScrollingRowIndex = 0;
            Invalidate();
        }

        // Match the original responsive breakpoints in logical pixels. Round shared
        // boundaries only once to avoid a seam through the artwork at fractional DPI.
        private void Arrange()
        {
            if (WindowState == FormWindowState.Minimized || IsDisposed) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            double width = w / scale, height = h / scale;
            bool narrow = width <= 660, smallScreen = width <= 760, shortScreen = height <= 510, wide = width >= 1200;
            edge = Px(narrow ? 16 : smallScreen ? 22 : Clamp(width * .038, 22, 72));
            head = Px(shortScreen ? 40 : Clamp(height * .0768, 46, 60));
            FrameHeader(head, Header, scale);
            foot = Px(shortScreen ? 25 : Clamp(height * .05, 28, 39));
            int hero = Px(shortScreen ? 207 : Clamp(Math.Min(height * .465, width * .38), 225, 490));
            int bar = Px(shortScreen ? 38 : Clamp(height * .074, 43, 57));
            int row = Px(shortScreen ? 30 : Clamp(height * .0572, 33, 46));
            int column = Px(Clamp(height * .044, 26, 34));
            float font = (wide ? 16 : narrow ? 12 : 13) * scale;
            float navFont = (wide ? 16f : narrow ? 12f : smallScreen ? 13f : 13.5f) * scale;
            float titleFont = (wide ? 19 : narrow ? 14 : 16) * scale;
            SetFont(ref heading, Sans, titleFont, FontStyle.Bold);
            SetFont(ref brand, "Georgia", 16 * scale, FontStyle.Italic);
            SetFont(ref small, Sans, (wide ? 14 : 12) * scale);
            SetFont(ref menuFont, Sans, font);
            options.Font = menuFont;
            options.MinimumSize = new Size(Px(wide ? 229 : 200), 0);
            options.Padding = new Padding(Px(5));
            foreach (ToolStripItem item in options.Items)
                if (!(item is ToolStripSeparator))
                {
                    item.AutoSize = false;
                    item.Size = new Size(Px(wide ? 219 : 190), Px(wide ? 39 : 35));
                }

            int gap = Px(smallScreen ? 1 : 5), icon = Px(29), buttonY = (head - Px(32)) / 2;
            // The title and the space between groups double as drag targets.
            // Keep the window controls in the same row as the listening tools.
            int frameGap = Px(narrow ? 6 : smallScreen ? 10 : 14);
            frameDivider = w - Px(108) - frameGap / 2;
            int x = w - Px(108) - frameGap;
            foreach (var b in new[] { more, reload, save, reports })
            {
                bool showReportIcon = width > 640;
                int caption = b.ResizeText(font, scale);
                int bw = b == reports ? caption + (showReportIcon ? Px(23) : 0) :
                    b == save && width > 900 ? caption + Px(23) : icon;
                if (b == save)
                {
                    divider = x - Px(smallScreen ? 4 : 5) - 1;
                    x = divider - gap - Px(smallScreen ? 8 : 10);
                }
                if (b == reports && width > 900) x -= Px(10);
                b.Compact = (b == reports && !showReportIcon) || (b == save && width <= 900);
                b.Invalidate();
                b.SetBounds(x - bw, buttonY, bw, Px(32));
                x -= bw + gap;
            }

            int navGap = Px(narrow ? 7 : smallScreen ? 11 : Clamp(width * .0205, 10, 34));
            int[] widths = periods.Select(b => Math.Max(Px(30), b.ResizeText(navFont, scale))).ToArray();
            int afterTitle = edge + Px(narrow ? 24 : 34) + Round(titleFont * 4.24);
            x = (afterTitle + reports.Left - widths.Sum() - navGap * 4) / 2;
            for (int i = 0; i < periods.Length; i++)
            {
                periods[i].SetBounds(x, 0, widths[i], head);
                x += widths[i] + navGap;
            }
            chart.SetBounds(0, head, w, hero);
            ArrangeAction();
            x = edge;
            for (int i = 0; i < tabs.Length; ++i)
            {
                float tabFont = (wide ? 16 : 14.5f) * scale;
                int caption = tabs[i].ResizeText(tabFont, scale);
                tabs[i].SetBounds(x, chart.Bottom + 1, caption, bar);
                x += tabs[i].Width + Px(Clamp(width * .035, 24, 50));
            }
            int y = tabs[0].Bottom;
            foreach (var grid in tables)
            {
                grid.SetBounds(edge, y, Math.Max(1, w - edge * 2), Math.Max(1, h - foot - y));
                grid.FormatRows(width, scale, row, column);
            }
            state.Font = small;
            state.Location = new Point(edge + Px(18), h - (foot + state.PreferredHeight) / 2);
            status.Font = menuFont;
            status.Padding = new Padding(Px(19), Px(9), Px(19), Px(9));
            status.MaximumSize = new Size(Round(.8 * w), 0);
            PlaceNotice();
            Invalidate();
        }

        private void ArrangeAction()
        {
            int width = emptyAction.ResizeText(13 * scale, scale);
            emptyAction.SetBounds(edge, chart.Height - Round(.14 * chart.Height) - Px(32), width + Px(28), Px(32));
        }

        private void PlaceNotice()
        {
            status.Location = new Point((ClientSize.Width - status.PreferredWidth) / 2,
                ClientSize.Height - foot - Px(16) - status.PreferredHeight);
        }

        private void Notify(string message)
        {
            if (String.IsNullOrEmpty(message)) return;
            status.Text = message;
            PlaceNotice();
            status.Visible = true;
            notice.Stop();
            notice.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (heading == null) return;
            var g = e.Graphics;
            int w = ClientSize.Width, h = ClientSize.Height;
            float logo = (w / scale <= 660 ? 20 : 26) * scale / 26;
            using (var b = new SolidBrush(Header)) g.FillRectangle(b, 0, 0, w, head);
            using (var p = new Pen(Rule))
            {
                g.DrawLine(p, 0, head - 1, w, head - 1);
                g.DrawLine(p, divider, (head - Px(13)) / 2, divider, (head + Px(13)) / 2);
                g.DrawLine(p, frameDivider, (head - Px(16)) / 2, frameDivider, (head + Px(16)) / 2);
                g.DrawLine(p, edge, tabs[0].Bottom - 1, w - edge, tabs[0].Bottom - 1);
                g.DrawLine(p, 0, h - foot, w, h - foot);
                g.DrawLine(p, state.Right + Px(9), h - foot / 2 - Px(5), state.Right + Px(9), h - foot / 2 + Px(5));
                p.Color = Color.FromArgb(48, 65, 88);
                g.DrawLine(p, 0, chart.Bottom, w, chart.Bottom);
            }
            DrawIcon(g, "Title", Gold, edge, head / 2f - 12 * logo, 20 * logo);
            int title = edge + Px(w / scale <= 660 ? 24 : 34);
            for (int i = 0; i < 4; i++)
                TextRenderer.DrawText(g, "听歌统计"[i].ToString(), heading,
                    new Rectangle(title + Round(heading.Size * 1.06 * i), 0, Px(26), head), Ink, TextFlags);
            TextRenderer.DrawText(g, tab == 2 ? "按结束时间倒序" : "按累计时长排序", small,
                new Rectangle(w - edge - Px(154), tabs[0].Top, Px(154), tabs[0].Height), Dim, TextFlags | TextFormatFlags.Right);
            DrawIcon(g, "Lock", Dim, edge, h - foot / 2f - Px(7), Px(14));
            TextRenderer.DrawText(g, "按播放结束时的本地日期统计", small,
                new Rectangle(state.Right + Px(20), h - foot, Px(240), foot), Color.FromArgb(170, 187, 208), TextFlags);
            TextRenderer.DrawText(g, "StillLyrics", brand, new Rectangle(w - edge - Px(110), h - foot, Px(110), foot),
                Color.FromArgb(230, 206, 177), TextFlags | TextFormatFlags.Right);
            var thumb = ScrollThumb();
            if (!thumb.IsEmpty && (trackHover || tables[tab].ContainsFocus || thumbOffset >= 0 || tables[tab].Hovering))
                using (var b = new SolidBrush(Color.FromArgb(93, 113, 137))) g.FillRectangle(b, thumb);
        }

        private Rectangle ScrollThumb()
        {
            var grid = tables[tab];
            int visible = grid.DisplayedRowCount(false);
            if (visible <= 0 || visible >= grid.RowCount) return Rectangle.Empty;
            int height = Math.Max(Px(24), Round(grid.Height * (double)visible / grid.RowCount));
            int y = grid.Top + Round((grid.Height - height) * (double)grid.FirstDisplayedScrollingRowIndex / (grid.RowCount - visible));
            return new Rectangle(ClientSize.Width - Px(9), y, Px(6), height);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || heading == null) return;
            var thumb = ScrollThumb();
            var grid = tables[tab];
            if (thumb.IsEmpty || e.X < thumb.Left - Px(3) || e.Y < grid.Top || e.Y > grid.Bottom) return;
            grid.Focus();
            thumbOffset = thumb.Contains(e.Location) ? e.Y - thumb.Y : thumb.Height / 2;
            Capture = true;
            OnMouseMove(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (heading == null) return;
            var grid = tables[tab];
            bool over = e.X >= grid.Right && e.Y >= grid.Top && e.Y < grid.Bottom;
            if (trackHover != over) { trackHover = over; Invalidate(); }
            if (thumbOffset < 0) return;
            var thumb = ScrollThumb();
            if (thumb.IsEmpty) return;
            double ratio = Clamp((e.Y - grid.Top - thumbOffset) / (double)Math.Max(1, grid.Height - thumb.Height), 0, 1);
            grid.FirstDisplayedScrollingRowIndex = Round((grid.RowCount - grid.DisplayedRowCount(false)) * ratio);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (trackHover) { trackHover = false; Invalidate(); }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            thumbOffset = -1;
            Invalidate();
        }

        private void ShowHelp(object sender, EventArgs e)
        {
            using (var dialog = new NativeFrame { Text = "统计与记录", CanResize = false, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, BackColor = Surface, ForeColor = Ink,
                Size = new Size(Px(440), Px(330)) })
            using (var type = new Font(Sans, 14 * scale, GraphicsUnit.Pixel))
            {
                dialog.FrameHeader(Px(56), Surface, scale);
                var body = new Label { Text = "按每次播放结束时的本地时间归类。榜单按累计听歌时长排列，播放明细按结束时间倒序。\r\n\r\n" +
                    "月亮外圈从正上方开始，顺时针对应下方的时间轴。线越长，听得越久。移动到柱上或用方向键逐项查看，按 Esc 回到峰值。\r\n\r\n" +
                    "通过右上角「…」开始或暂停记录、导入 Spotify 历史或清空统计。仅保存在本机，关闭本窗口不影响记录。清空会同时关闭记录，保留原始导入文件和歌词库。",
                    Font = type, ForeColor = Color.FromArgb(214, 222, 234), AutoSize = true,
                    MaximumSize = new Size(Px(384), 0), Location = new Point(Px(28), Px(59)) };
                var ok = Command("CloseHelp", "知道了", "Action", (s, a) => dialog.Close());
                ok.ResizeText(14 * scale, scale);
                dialog.Controls.AddRange(new Control[] { body, ok });
                ok.SetBounds(Px(340), body.Bottom + Px(20), Px(72), Px(32));
                dialog.Size = new Size(Px(440), ok.Bottom + Px(22));
                dialog.AcceptButton = dialog.CancelButton = ok;
                dialog.Paint += (s, a) => {
                    TextRenderer.DrawText(a.Graphics, dialog.Text, heading, new Rectangle(Px(28), 0, Px(300), Px(56)), Ink, TextFlags);
                    using (var p = new Pen(Color.FromArgb(99, 116, 138)))
                        a.Graphics.DrawRectangle(p, 0, 0, dialog.Width - 1, dialog.Height - 1);
                };
                dialog.ShowDialog(this);
            }
        }

        // DataGridView provides keyboard navigation and virtualized data. Custom
        // cell painting avoids the system table chrome and keeps the old columns.
        private sealed class RankingGrid : DataGridView
        {
            private readonly int index;
            private int hover = -1, padding, wheel;
            private Font body, label, rank, first, stamp;
            internal bool Hovering { get { return hover >= 0; } }

            internal RankingGrid(int index)
            {
                this.index = index;
                DoubleBuffered = true;
                VirtualMode = ReadOnly = true;
                RowHeadersVisible = AllowUserToAddRows = AllowUserToDeleteRows = false;
                AllowUserToResizeRows = AllowUserToResizeColumns = MultiSelect = EnableHeadersVisualStyles = false;
                BorderStyle = BorderStyle.None;
                ScrollBars = ScrollBars.None;
                BackgroundColor = Paper;
                CellBorderStyle = DataGridViewCellBorderStyle.None;
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
                SelectionMode = DataGridViewSelectionMode.FullRowSelect;
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
                string[] columns = index == 0 ? new[] { "排名", "歌曲", "艺人", "播放次数", "累计时长" } :
                    index == 1 ? new[] { "排名", "艺人", "歌曲数", "播放次数", "累计时长" } :
                    new[] { "播放结束", "歌曲", "艺人", "来源", "时长" };
                foreach (string name in columns)
                    Columns.Add(new DataGridViewTextBoxColumn { HeaderText = name, SortMode = DataGridViewColumnSortMode.NotSortable });
            }

            internal void FormatRows(double width, float scale, int height, int header)
            {
                float size = (width <= 660 ? 12 : (float)Clamp(width * .0157, 13, 16)) * scale;
                SetFont(ref body, Sans, size);
                SetFont(ref label, Sans, size * .91f);
                SetFont(ref rank, "Georgia", size * 1.31f, FontStyle.Italic);
                SetFont(ref first, "Georgia", size * 1.31f, FontStyle.Bold | FontStyle.Italic);
                SetFont(ref stamp, "Segoe UI", size * .93f);
                ColumnHeadersHeight = header;
                padding = Round(12 * scale);
                int a = index != 2 ? 8 : width <= 660 ? 24 : width <= 760 ? 23 : 20;
                int c = index == 1 ? 18 : index == 2 ? width <= 760 ? 18 : 21 : width <= 660 ? 19 : 25;
                int d = width <= 660 ? 20 : 18;
                int[] stops = { a, 100 - d - 12 - c, 100 - d - 12, 100 - d, 100 };
                int left = 0;
                for (int i = 0; i < stops.Length; ++i)
                {
                    int right = Round(Width * stops[i] / 100d);
                    Columns[i].Width = Math.Max(5, right - left);
                    left = right;
                }
                if (height != RowTemplate.Height)
                {
                    int count = RowCount, top = FirstDisplayedScrollingRowIndex;
                    RowTemplate.Height = height;
                    RowCount = 0;
                    RowCount = count;
                    if (top > 0) FirstDisplayedScrollingRowIndex = top;
                    ClearSelection();
                }
                Invalidate();
            }

            protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
            {
                if (e.ColumnIndex < 0 || body == null) { base.OnCellPainting(e); return; }
                bool header = e.RowIndex < 0;
                var bounds = e.CellBounds;
                var g = e.Graphics;
                bool active = !header && (hover == e.RowIndex || (Focused && CurrentCell != null && CurrentCell.RowIndex == e.RowIndex));
                using (var brush = new SolidBrush(active ? Color.FromArgb(24, 38, 58) : Paper))
                    g.FillRectangle(brush, bounds);
                using (var pen = new Pen(Color.FromArgb(29, 43, 62)))
                    g.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
                int col = e.ColumnIndex;
                var font = header ? label : col != 0 ? body : index == 2 ? stamp : e.RowIndex == 0 ? first : rank;
                var color = header ? Dim : col == 1 ? Color.FromArgb(255, 248, 235) :
                    col == 4 ? Ink : col != 0 ? Color.FromArgb(215, 227, 241) :
                    index == 2 ? Color.FromArgb(189, 205, 224) : e.RowIndex == 0 ? Gold : Color.FromArgb(176, 194, 217);
                if (col < 3) bounds.Width = Math.Max(1, bounds.Width - padding);
                TextRenderer.DrawText(g, Convert.ToString(e.FormattedValue), font, bounds, color,
                    TextFlags | (col >= 3 ? TextFormatFlags.Right : TextFormatFlags.Left));
                e.Handled = true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (RowCount == 0 && body != null)
                    TextRenderer.DrawText(e.Graphics, "这个时段暂无播放记录", label,
                        new Rectangle(0, ColumnHeadersHeight, Width, label.Height * 3), Dim,
                        TextFlags | TextFormatFlags.HorizontalCenter);
                if (Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1), Gold, Paper);
            }

            protected override void OnCellMouseEnter(DataGridViewCellEventArgs e)
            {
                base.OnCellMouseEnter(e);
                Highlight(e.RowIndex);
            }

            private void Highlight(int row)
            {
                if (hover == row) return;
                if (hover >= 0 && hover < RowCount) InvalidateRow(hover);
                hover = row;
                if (hover >= 0 && hover < RowCount) InvalidateRow(hover);
                if (Parent != null) Parent.Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Highlight(-1); }
            protected override void OnMouseWheel(MouseEventArgs e)
            {
                int visible = DisplayedRowCount(false);
                if (visible <= 0 || visible >= RowCount) return;
                int step = SystemInformation.MouseWheelScrollLines;
                if (step < 0) step = visible;
                wheel += e.Delta * step;
                int delta = wheel / SystemInformation.MouseWheelScrollDelta;
                wheel %= SystemInformation.MouseWheelScrollDelta;
                if (delta == 0) return;
                FirstDisplayedScrollingRowIndex = Math.Max(0, Math.Min(RowCount - visible, FirstDisplayedScrollingRowIndex - delta));
                Highlight(HitTest(e.X, e.Y).RowIndex);
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    foreach (var f in new[] { body, label, rank, first, stamp }) if (f != null) f.Dispose();
                base.Dispose(disposing);
            }
        }

        private void CellValue(int tab, DataGridViewCellValueEventArgs e)
        {
            if (stats == null || e.RowIndex < 0) return;
            int i = e.RowIndex;
            if (tab == 2)
            {
                if (i >= stats.Plays.Count) return;
                var item = stats.Plays[i];
                switch (e.ColumnIndex)
                {
                    case 0: e.Value = item.EndUtc.ToLocalTime().ToString("yy.MM.dd HH:mm"); break;
                    case 1: e.Value = item.Title; break;
                    case 2: e.Value = item.Artist; break;
                    case 3: e.Value = item.Id[0] == 'S' ? "Spotify" : "本机"; break;
                    case 4: e.Value = ListeningStats.Duration(item.Milliseconds); break;
                }
                return;
            }
            var list = tab == 0 ? stats.Songs : stats.Artists;
            if (i >= list.Count) return;
            var entry = list[i];
            switch (e.ColumnIndex)
            {
                case 0: e.Value = (i + 1).ToString("00"); break;
                case 1: e.Value = entry.Name; break;
                case 2: e.Value = entry.Detail; break;
                case 3: e.Value = entry.Count.ToString("N0"); break;
                case 4: e.Value = ListeningStats.Duration(entry.Milliseconds); break;
            }
        }

        private void Display(ListeningStats result, bool reset)
        {
            stats = result;
            bool hasData = result != null && result.Plays.Count > 0;
            bool all = Ranges[period] == -1;
            chart.Display(result, Ranges[period], recording);
            emptyAction.Visible = !hasData;
            if (!hasData)
            {
                emptyAction.Text = result == null ? "重新读取" : !all ? "查看全部记录" :
                    recording ? "导入 Spotify 历史…" : "开始记录";
                emptyAction.AccessibleName = emptyAction.Text;
                ArrangeAction();
            }
            for (int i = 0; i < tables.Length; i++)
            {
                var grid = tables[i];
                int count = !hasData ? 0 : i == 0 ? result.Songs.Count : i == 1 ? result.Artists.Count : result.Plays.Count;
                if (reset) grid.RowCount = 0;
                grid.RowCount = count;
                grid.ClearSelection();
                grid.Invalidate();
            }
            Invalidate();
        }
    }
}
