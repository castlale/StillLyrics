using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StillLyrics
{
    internal static class ReportStyle
    {
        internal static readonly Color Navy = Color.FromArgb(13, 26, 44), Header = Color.FromArgb(10, 23, 41),
            Gold = Color.FromArgb(255, 208, 146), Ink = Color.FromArgb(255, 244, 228),
            Dim = Color.FromArgb(183, 198, 217), Line = Color.FromArgb(39, 55, 76);

        internal static GraphicsPath Rounded(float w, float h, float r)
        {
            var path = new GraphicsPath();
            float d = r * 2;
            path.AddArc(.5f, .5f, d, d, 180, 90);
            path.AddArc(w - d - .5f, .5f, d, d, 270, 90);
            path.AddArc(w - d - .5f, h - d - .5f, d, d, 0, 90);
            path.AddArc(.5f, h - d - .5f, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void Focus(Control owner, Graphics g)
        {
            using (var pen = new Pen(Gold) { DashStyle = DashStyle.Dot })
                g.DrawRectangle(pen, 1, 1, Math.Max(0, owner.Width - 3), Math.Max(0, owner.Height - 3));
        }
    }

    internal sealed class ReportButton : Button
    {
        internal enum Look { Period, Page, Refresh, Play, Save, Video, Hours }
        private readonly Look look;
        internal bool Selected;
        private bool over;
        internal ReportButton(string name, string text, Look look)
        {
            this.look = look;
            Name = name;
            Text = text;
            UseMnemonic = false;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            if (look == Look.Refresh) AccessibleName = "刷新本机记录";
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ReportInk.Setup(g);
            float u = g.DpiX / 96f, x = Width * .5f, y = Height * .5f;
            bool hover = over && Enabled, small = FindForm().ClientSize.Width <= 800*u;
            bool action = look == Look.Save || look == Look.Video;
            var color = Selected || hover || look == Look.Play ? ReportStyle.Gold : ReportStyle.Dim;
            float size = (look == Look.Page || look == Look.Hours ? (small ? 13 : 14) : look == Look.Play ? 14 : 15) * u;
            if (look == Look.Refresh) color = hover ? ReportStyle.Gold : ReportStyle.Ink;
            if (action)
            {
                bool primary = look == Look.Save;
                color = primary ? Color.FromArgb(20,34,54) : ReportStyle.Gold;
                using (var path = ReportStyle.Rounded(Width, Height, u*6))
                using (var border = new Pen(ReportStyle.Gold, u))
                using (var fill = new SolidBrush(primary ? (hover ? Color.FromArgb(255,223,174) : ReportStyle.Gold)
                    : hover ? Color.FromArgb(41,46,55) : ReportStyle.Navy))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(border, path);
                }
            }
            if (!Enabled) color = Color.FromArgb(145, color);
            if (Selected && look == Look.Period)
                using (var b = new SolidBrush(ReportStyle.Gold)) g.FillRectangle(b, 0, Height - 3*u, Width, 3*u);
            if (look == Look.Hours && FindForm().ClientSize.Width > 680*u)
            {
                float left = x - size*2.5f - 3*u;
                using (var hand = new Pen(hover ? color : ReportStyle.Gold, 1.4f*u))
                {
                    g.DrawEllipse(hand,left-6*u,y-6*u,12*u,12*u);
                    g.DrawLines(hand,new[] { new PointF(left,y-4*u), new PointF(left,y), new PointF(left+3*u,y+1.5f*u) });
                }
                x += 9*u;
            }
            if (look == Look.Page && FindForm().ClientSize.Width > 680*u)
            {
                float mid = x - (size*2 + 4*u), r = 5*u;
                using (var brush = new SolidBrush(Selected ? color : Color.FromArgb(55, color)))
                    g.FillPolygon(brush, new[] { new PointF(mid-r,y), new PointF(mid,y-r), new PointF(mid+r,y), new PointF(mid,y+r) });
                x += (small ? 6 : 8)*u;
            }
            bool symbol = action && FindForm().ClientSize.Width > 680*u && Text != "取消生成";
            if (symbol || look == Look.Refresh)
            {
                var state = g.Save();
                float cx = x;
                if (symbol)
                {
                    float textWidth = ReportInk.Measure(g, Text, size, "sans", 600);
                    cx -= (textWidth + 7*u) / 2;
                    x += 13*u;
                }
                g.TranslateTransform(cx, y);
                g.ScaleTransform(u, u);
                using (var p = new Pen(color, 1.55f) { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round })
                {
                    if (look == Look.Refresh)
                    {
                        g.DrawArc(p, -6.5f, -6.5f, 13, 13, 5, 324);
                        g.DrawLines(p, new Point[] { new Point(6,-6),new Point(6,-1),new Point(1,-1) });
                    }
                    else if (look == Look.Video)
                        g.DrawPolygon(p, new Point[] { new Point(-4,-7),new Point(7,0),new Point(-4,7) });
                    else
                    {
                        g.DrawLine(p, 0,-8,0,2);
                        g.DrawLines(p, new Point[] { new Point(-4,-2),new Point(0,2),new Point(4,-2) });
                        g.DrawLines(p, new Point[] { new Point(-7,2),new Point(-7,7),new Point(7,7),new Point(7,2) });
                    }
                }
                g.Restore(state);
            }
            if (look != Look.Refresh)
                ReportInk.Text(g, Text, x, y + size*.35f, size, color, "sans", action || Selected ? 600 : 400,
                    "center", Width - (symbol ? 33 : 3)*u);
            if (Focused && ShowFocusCues) ReportStyle.Focus(this,g);
        }
    }

    internal sealed class ReportTabs : Panel
    {
        private readonly ReportButton[] tabs = new ReportButton[3];
        private int selected;
        internal event EventHandler SelectedIndexChanged;
        internal int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value < 0 || value >= tabs.Length || value == selected) return;
                selected = value;
                RefreshSelection();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }
        internal ReportTabs(string name, string[] titles, bool pages)
        {
            Name = name;
            AccessibleName = pages ? "分享图类型" : "报告类型";
            BackColor = Color.Transparent;
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                var button = tabs[i] = new ReportButton(name+i, titles[i],
                    pages ? ReportButton.Look.Page : ReportButton.Look.Period);
                button.Click += (s, e) => SelectedIndex = index;
                button.PreviewKeyDown += (s, e) => {
                    if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Left) e.IsInputKey = true;
                };
                button.KeyDown += (s, e) => {
                    if (e.KeyCode != Keys.Left && e.KeyCode != Keys.Right) return;
                    e.SuppressKeyPress = true;
                    SelectedIndex = (index + (e.KeyCode == Keys.Right ? 1 : 2)) % 3;
                    if (Enabled) tabs[selected].Focus();
                };
                Controls.Add(button);
            }
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            for (int i = 0; i < tabs.Length; ++i)
            {
                tabs[i].Selected = selected == i;
                tabs[i].AccessibleDescription = selected == i ? "已选中" : "";
                tabs[i].Invalidate();
            }
        }
        internal void Arrange(int gap)
        {
            int w = (Width - gap * 2) / 3;
            for (int i = 0; i < tabs.Length; i++) tabs[i].SetBounds((w + gap)*i,0,w,Height);
        }
    }

    internal sealed class ReportToggle : CheckBox
    {
        internal ReportToggle(string name, string label)
        {
            Name = name; Text = label; Checked = true;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            BackColor = ReportStyle.Navy;
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ReportInk.Setup(g);
            float u = g.DpiX / 96f, y = Height / 2f;
            bool narrow = FindForm().ClientSize.Width <= 700*u;
            float side = 17*u, size = (narrow ? 13 : 14)*u;
            Color gold = Enabled ? ReportStyle.Gold : ReportStyle.Dim;
            using (var b = new SolidBrush(Checked ? gold : ReportStyle.Navy))
            using (var border = new Pen(Checked ? gold : ReportStyle.Dim, u))
            {
                g.FillRectangle(b, u, y-side/2, side-u, side-u);
                g.DrawRectangle(border,u,y-side/2,side-u,side-u);
            }
            if (Checked)
                using (var p = new Pen(ReportStyle.Navy, 2.7f*u))
                    g.DrawLines(p, new[] { new PointF(4*u,y),new PointF(8*u,y+3*u),new PointF(14*u,y-5*u) });
            ReportInk.Text(g,Text,side+(narrow?5:9)*u,y+.35f*size,size,Enabled?ReportStyle.Ink:ReportStyle.Dim,"sans",500);
            if (Focused && ShowFocusCues) ReportStyle.Focus(this,g);
        }
    }

    // Keep the Windows drop-down list, input methods and type-to-select behavior.
    internal sealed class ReportList : ComboBox
    {
        private readonly bool choice;
        internal ReportList(string name, string label, bool choice)
        {
            Name = name; AccessibleName = label;
            this.choice = choice;
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            MaxDropDownItems = 12;
            IntegralHeight = false;
            BackColor = choice ? Color.FromArgb(23,41,65) : ReportStyle.Header;
            ForeColor = ReportStyle.Ink;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            bool marked = (e.State & DrawItemState.Selected) != 0;
            using (var bg = new SolidBrush(marked ? Color.FromArgb(49,72,101) : BackColor))
                e.Graphics.FillRectangle(bg, e.Bounds);
            var area = Rectangle.Inflate(e.Bounds, -5, 0);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, area,
                marked ? ReportStyle.Gold : ReportStyle.Ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            ReportInk.Setup(g);
            float u = g.DpiX / 96f, y = Height / 2f, x = Width - 10*u, size = u * (choice ? 14 : 15);
            var color = Enabled ? ReportStyle.Ink : ReportStyle.Dim;
            ReportInk.Text(g, Text, (choice ? 9 : 2)*u, y + .35f*size, size, color, "sans",
                400, "left", Width - (choice ? 30 : 21)*u, choice ? 1 : .88f);
            using (var line = new Pen(color, 1.5f*u))
                g.DrawLines(line,new[] { new PointF(x-4*u,y-2*u),new PointF(x,y+2*u),new PointF(x+4*u,y-2*u) });
            if (Focused && ShowFocusCues) ReportStyle.Focus(this,g);
        }
    }

    internal sealed class ReportSeek : Control
    {
        private int value = 10000;
        internal int Maximum { get { return 10000; } }
        internal int Value
        {
            get { return value; }
            set { this.value = Math.Max(0, Math.Min(Maximum, value)); Invalidate(); }
        }
        internal event EventHandler Scroll;
        internal ReportSeek()
        {
            Name = "Seek";
            AccessibleName = "故事播放进度";
            AccessibleRole = AccessibleRole.Slider;
            DoubleBuffered = ResizeRedraw = TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }
        private void MoveThumb(int t)
        {
            Value = t;
            AccessibleDescription = (value / 1000.0).ToString("0.00") + " 秒，共 10 秒";
            if (Scroll != null) Scroll(this, EventArgs.Empty);
        }
        private void Drag(int x)
        {
            float r = Height / 4f;
            MoveThumb((int)Math.Round((x-r) * Maximum / Math.Max(1,Width-2*r)));
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { Focus(); Capture = true; Drag(e.X); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && e.Button == MouseButtons.Left) Drag(e.X);
        }
        protected override bool IsInputKey(Keys keyData)
        {
            return (keyData >= Keys.PageUp && keyData <= Keys.Down) || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Home: MoveThumb(0); break;
                case Keys.End: MoveThumb(Maximum); break;
                case Keys.Left: case Keys.Down: MoveThumb(value-50); break;
                case Keys.Right: case Keys.Up: MoveThumb(value+50); break;
                case Keys.PageUp: MoveThumb(value+1000); break;
                case Keys.PageDown: MoveThumb(value-1000); break;
                default: return;
            }
            e.SuppressKeyPress = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = g.DpiX / 96f, r = Height/4f, y = Height/2f, x = r + (Width - 2*r)*value/Maximum;
            using (var ink = new SolidBrush(Enabled ? ReportStyle.Gold : ReportStyle.Dim))
            using (var bg = new SolidBrush(Color.FromArgb(60,63,69)))
            using (var edge = new Pen(Color.Gray,u))
            {
                g.FillRectangle(bg, 2*u, y-3*u, Width - 4*u, 6*u);
                g.DrawRectangle(edge, 2*u, y-3*u, Width - 4*u, 6*u);
                g.FillRectangle(ink, 2*u, y-3*u, x-2*u, 6*u);
                g.FillEllipse(ink,x-r,y-r,2*r,2*r);
            }
            if (Focused && ShowFocusCues) ReportStyle.Focus(this,g);
        }
    }
}
