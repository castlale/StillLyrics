using System;
using System.Drawing;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class HourDialWindow
    {
        private sealed class HourView : Control
        {
            private readonly HourDialWindow owner;
            private readonly bool isRing;
            private int hover = -1, typed = -1, typedAt, pointer = -1;
            private int pressedY, savedHour, savedFirst;
            private bool turning, scrolling;
            internal int HoverHour { get { return hover; } }

            internal HourView(HourDialWindow owner, bool isRing)
            {
                this.owner = owner;
                this.isRing = isRing;
                Name = isRing ? "HourRing" : "HourRows";
                AccessibleRole = isRing ? AccessibleRole.Slider : AccessibleRole.List;
                AccessibleDescription = isRing ? "沿环拖动或按左右键选择时段，数字键直接选时。" :
                    "上下键选时，滚动仅移动列表。Home 和 End 到首尾。";
                SetStyle(ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw |
                    ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
                BackColor = Blue;
                TabStop = true;
            }

            internal void Announce(string value)
            {
                AccessibleName = (isRing ? "时段选择，" : "每小时的收听时长，") + value;
                if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                ReportInk.Setup(g);
                g.Clear(Blue);
                if (isRing) owner.PaintRing(g);
                else owner.PaintRows(g);
                if (Focused && ShowFocusCues) DrawFocus(g, ClientRectangle);
            }

            protected override void OnGotFocus(EventArgs e)
            {
                base.OnGotFocus(e);
                if (!isRing && pointer < 0) owner.Pick(owner.SelectedHour);
                Invalidate();
            }

            protected override void OnLostFocus(EventArgs e)
            {
                CancelDrag();
                typed = -1;
                base.OnLostFocus(e);
                Invalidate();
            }

            protected override bool IsInputKey(Keys keyData)
            {
                return (keyData & Keys.Modifiers) == Keys.None &&
                    (keyData >= Keys.PageUp && keyData <= Keys.Down) || base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (pointer >= 0 || e.Modifiers != Keys.None) return;
                int dest = owner.SelectedHour;
                Keys key = e.KeyCode;
                if (key >= Keys.NumPad0 && key <= Keys.NumPad9) key = Keys.D0 + (key - Keys.NumPad0);
                if (key >= Keys.D0 && key <= Keys.D9)
                {
                    int digit = key - Keys.D0;
                    int now = Environment.TickCount;
                    int number = typed * 10 + digit;
                    if (typed >= 0 && unchecked((uint)(now - typedAt)) < 800 && number < 24)
                    {
                        typed = -1;
                        dest = number;
                    }
                    else dest = typed = digit;
                    typedAt = now;
                }
                else
                {
                    typed = -1;
                    switch (key)
                    {
                        case Keys.Home: dest = 0; break;
                        case Keys.End: dest = 23; break;
                        case Keys.Left: dest--; break;
                        case Keys.Right: dest++; break;
                        case Keys.Up: dest += isRing ? 1 : -1; break;
                        case Keys.Down: dest += isRing ? -1 : 1; break;
                        case Keys.PageUp: dest += isRing ? 6 : -VisibleHours; break;
                        case Keys.PageDown: dest += isRing ? -6 : VisibleHours; break;
                        default: return;
                    }
                }
                owner.Pick(dest);
                e.SuppressKeyPress = true;
            }

            private int Hit(Point p, bool dragging)
            {
                if (!isRing) return ClientRectangle.Contains(p) ? owner.FirstVisibleHour + p.Y * VisibleHours / Height : -1;
                double x = p.X - Width * .5, y = Height * .5 - p.Y;
                double r = Math.Sqrt(x*x + y*y) / Width;
                if (r < (dragging ? .15 : .25) || (!dragging && r > .5)) return -1;
                return (24 + (int)Math.Round(Math.Atan2(x,y) * 12 / Math.PI)) % 24;
            }

            private void BeginDrag(int id, Point p)
            {
                if (pointer >= 0) return;
                pointer = id;
                Focus();
                pressedY = p.Y;
                savedFirst = owner.FirstVisibleHour;
                savedHour = owner.SelectedHour;
                hover = -1;
                turning = isRing && Hit(p, false) >= 0;
                scrolling = false;
                if (id == 0) Capture = true;
                if (turning) DragTo(p);
            }

            private void DragTo(Point p)
            {
                if (turning)
                {
                    int h = Hit(p, true);
                    if (h >= 0 && h != owner.SelectedHour) owner.Pick(h);
                    return;
                }
                int delta = pressedY - p.Y;
                if (Math.Abs(delta) > owner.Px(5)) scrolling = true;
                if (scrolling)
                    owner.ScrollTo(savedFirst + (int)Math.Round(delta * (double)VisibleHours / owner.rows.Height));
            }

            private void Release(Point p)
            {
                DragTo(p);
                if (!isRing && !scrolling)
                {
                    int h = Hit(p, false);
                    if (h >= 0) owner.Pick(h);
                }
                ResetPointer();
            }

            private void ResetPointer()
            {
                bool mouse = pointer == 0;
                pointer = -1;
                if (mouse) Capture = false;
                Invalidate();
            }

            internal bool CancelDrag()
            {
                if (pointer < 0) return false;
                ResetPointer();
                owner.Pick(savedHour);
                owner.ScrollTo(savedFirst);
                return true;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left) BeginDrag(0, e.Location);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (pointer == 0) DragTo(e.Location);
                else if (pointer < 0)
                {
                    int next = Hit(e.Location, false);
                    Cursor = next < 0 ? Cursors.Default : Cursors.Hand;
                    if (next != hover) { hover = next; Invalidate(); }
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                hover = -1;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (pointer == 0 && e.Button == MouseButtons.Left) Release(e.Location);
                base.OnMouseUp(e);
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                if (pointer == 0 && !Capture) CancelDrag();
                base.OnMouseCaptureChanged(e);
            }

            protected override void WndProc(ref Message m)
            {
                // Handle a single touch or pen contact, including implicit capture cancellation.
                const int Update = 0x245, Down = 0x246, Up = 0x247, CaptureChanged = 0x24c;
                if (m.Msg == Down || m.Msg == Update || m.Msg == Up || m.Msg == CaptureChanged)
                {
                    int bits = unchecked((int)m.WParam.ToInt64());
                    int id = bits & 0xffff;
                    Point point = PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
                    if (m.Msg == Down) BeginDrag(id, point);
                    else if (id == pointer)
                    {
                        if (m.Msg == CaptureChanged || (bits & 0x80000000) != 0) CancelDrag();
                        else if (m.Msg == Up) Release(point);
                        else DragTo(point);
                    }
                    m.Result = IntPtr.Zero;
                    return;
                }
                base.WndProc(ref m);
            }
        }
    }
}
