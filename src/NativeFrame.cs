using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace StillLyrics
{
    // Keep a real, resizable top-level HWND. The non-client calculation gives the
    // navigation bar the entire window, including the former caption area.
    internal class NativeFrame : Form
    {
        private const int WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84, WM_GETMINMAXINFO = 0x24;
        private const int WM_NCPAINT = 0x85, WM_NCACTIVATE = 0x86;
        private const int WS_THICKFRAME = 0x40000, WS_SYSMENU = 0x80000;
        private const int WS_MINIMIZEBOX = 0x20000, WS_MAXIMIZEBOX = 0x10000;
        private int header;
        private double unit = 1;
        private Color bar;
        private string caption;
        private bool resize = true;
        private readonly FrameButton[] commands = new FrameButton[3];

        internal NativeFrame()
        {
            FormBorderStyle = FormBorderStyle.None;
            ResizeRedraw = true;
        }

        internal bool CanResize
        {
            get { return resize; }
            set { if (resize != value) { resize = value; if (IsHandleCreated) UpdateStyles(); } }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.Style |= WS_SYSMENU;
                // Only the live HWND needs a sizing border. WinForms also queries
                // CreateParams for its restore calculations, where it must not
                // add any border to the client size returned by WM_NCCALCSIZE.
                if (CanResize && !IsHandleCreated) p.Style |= WS_THICKFRAME;
                if (MinimizeBox) p.Style |= WS_MINIMIZEBOX;
                if (MaximizeBox) p.Style |= WS_MAXIMIZEBOX;
                return p;
            }
        }

        private int Scaled(double n) { return (int)Math.Round(n * unit); }

        internal void FrameHeader(int height, Color color, double scale, string title = null)
        {
            header = height;
            unit = scale;
            bar = color;
            caption = title;
            if (commands[0] == null)
            {
                for (int i = 0; i < commands.Length; i++)
                {
                    var b = commands[i] = new FrameButton(this, i);
                    Controls.Add(b);
                    b.BringToFront();
                }
            }
            LayoutHeader();
        }

        private void LayoutHeader()
        {
            if (commands[2] == null || IsDisposed || Disposing || WindowState == FormWindowState.Minimized) return;
            int slot = 0;
            bool normal = WindowState == FormWindowState.Normal;
            for (int i = 0; i < commands.Length; i++)
            {
                var b = commands[i];
                bool show = i == 0 || (i == 1 ? MaximizeBox : MinimizeBox);
                b.Visible = show;
                if (!show) continue;
                b.AccessibleName = i == 0 ? "关闭" : i == 2 ? "最小化" : normal ? "最大化" : "还原";
                b.BackColor = bar;
                int h = Math.Min(Scaled(36),header);
                int end = ClientSize.Width - Scaled(slot * 36);
                int start = ClientSize.Width - Scaled(++slot * 36);
                b.SetBounds(start, (header - h)/2, end-start, h);
                b.Invalidate();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (commands != null) LayoutHeader();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (caption == null) return;
            using (var fill = new SolidBrush(bar))
                e.Graphics.FillRectangle(fill, 0, 0, ClientSize.Width, header);
            int end = ClientSize.Width - Scaled(36 * (1 + (MinimizeBox ? 1 : 0) + (MaximizeBox ? 1 : 0)));
            TextRenderer.DrawText(e.Graphics, caption, Font, new Rectangle(Scaled(14),0,Math.Max(1,end-Scaled(18)),header),
                bar.GetBrightness() < .5f ? Color.WhiteSmoke : SystemColors.ControlText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        protected override void WndProc(ref Message m)
        {
            // The entire frame belongs to the client. Keep default activation
            // processing, but tell DefWindowProc not to repaint a sizing border
            // over the client when focus changes.
            if (m.Msg == WM_NCCALCSIZE || m.Msg == WM_NCPAINT) { m.Result = IntPtr.Zero; return; }
            if (m.Msg == WM_NCACTIVATE) m.LParam = new IntPtr(-1);
            if (m.Msg == 0x007c && m.WParam.ToInt64() == -16 && CanResize)
            {
                // WM_STYLECHANGING, GWL_STYLE. Keep native edge resizing and
                // desktop snapping when WinForms refreshes the window styles.
                Marshal.WriteInt32(m.LParam,4,Marshal.ReadInt32(m.LParam,4) | WS_THICKFRAME);
            }
            if (m.Msg == WM_NCHITTEST)
            {
                var point = PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
                int grip = CanResize && WindowState == FormWindowState.Normal ? Scaled(5) : 0;
                bool left = point.X < grip, right = point.X >= ClientSize.Width - grip;
                bool top = point.Y < grip, bottom = point.Y >= ClientSize.Height - grip;
                int result = top ? (left ? 13 : right ? 14 : 12) :
                    bottom ? (left ? 16 : right ? 17 : 15) : left ? 10 : right ? 11 :
                    point.Y < header ? 2 : 1;
                m.Result = (IntPtr)result;
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == WM_GETMINMAXINFO && m.LParam != IntPtr.Zero && MaximizeBox)
            {
                // A standard frame extends past the monitor when maximized.
                // Here the whole window is content, so exactly fit the work area.
                var screen = Screen.FromHandle(m.HWnd);
                var work = screen.WorkingArea;
                Marshal.WriteInt32(m.LParam,8,work.Width);
                Marshal.WriteInt32(m.LParam,12,work.Height);
                Marshal.WriteInt32(m.LParam,16,work.Left-screen.Bounds.Left);
                Marshal.WriteInt32(m.LParam,20,work.Top-screen.Bounds.Top);
            }
        }

        private sealed class FrameButton : Button
        {
            private readonly NativeFrame window;
            private readonly int command;
            private bool hot;
            internal FrameButton(NativeFrame window, int command)
            {
                this.window = window;
                this.command = command;
                Name = new[] { "FrameClose", "FrameMaximize", "FrameMinimize" }[command];
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                TabStop = false;
                DoubleBuffered = true;
            }

            // LayoutHeader already gets the scaled padding and DPI. Scaling
            // these bounds a second time would move the buttons off-screen.
            protected override void ScaleControl(SizeF factor, BoundsSpecified specified) { }

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                if (command == 0) window.Close();
                else if (command == 2) window.WindowState = FormWindowState.Minimized;
                else window.WindowState = window.WindowState == FormWindowState.Normal ?
                    FormWindowState.Maximized : FormWindowState.Normal;
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                bool dark = BackColor.GetBrightness() < .5f;
                var ink = dark ? Color.FromArgb(220,230,242) : SystemColors.ControlText;
                if (hot && command == 0) ink = Color.White;
                g.Clear(hot ? command == 0 ? Color.FromArgb(196,43,28) :
                    dark ? ControlPaint.Light(BackColor,.13f) : ControlPaint.Dark(BackColor,.08f) : BackColor);
                int d = window.Scaled(5), x = Width/2-d, y = Height/2-d, r = window.Scaled(2);
                using (var pen = new Pen(ink,Math.Max(1,window.Scaled(1))))
                {
                    if (command == 2) g.DrawLine(pen,x,y+d,x+d*2,y+d);
                    else if (command == 1)
                    {
                        if (window.WindowState != FormWindowState.Maximized) g.DrawRectangle(pen,x,y,d*2,d*2);
                        else
                        {
                            g.DrawRectangle(pen,x,y+r,d*2-r,d*2-r);
                            g.DrawLines(pen,new[] { new Point(x+r,y+r),new Point(x+r,y),new Point(x+d*2,y),
                                new Point(x+d*2,y+d*2-r),new Point(x+d*2-r,y+d*2-r) });
                        }
                    }
                    else
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.DrawLine(pen,x,y,x+d*2,y+d*2);
                        g.DrawLine(pen,x+d*2,y,x,y+d*2);
                    }
                }
            }
        }
    }
}
