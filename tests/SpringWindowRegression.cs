#if !COMPACT_PREVIEW
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private void CheckSpringWindow()
        {
            double at = 4000;
            foreach (int zoom in new[] { 75, 150, 100 })
            {
                View.Zoom = zoom;
                ApplyAppearance(true);
                var home = Bounds;
                var inside = new Point(Left + Width / 2, Bottom - 3);
                var outside = new Point(Right + 30, Bottom);
                var face = lyricFont;
                RefreshVisibility(inside, at, false);
                RefreshVisibility(inside, at + 36, false);
                if (SpringBounds.Height != Math.Round(Height * 1.054) || SpringBounds.Width >= Width ||
                    Bounds != home || !passMouse || Math.Abs(Opacity - .8) > .01)
                    throw new InvalidOperationException("Windup geometry or click-through");
                RefreshVisibility(inside, at + 180, false);
                if (Visible || SlideMoving || slidePixels != Height)
                    throw new InvalidOperationException("Exit must complete at 180 ms");
                RefreshVisibility(outside, at + 200, false);
                RefreshVisibility(outside, at + 353, false);
                if (Bounds != home || SpringBounds.Height != Math.Round(Height * 1.107797587518) ||
                    SpringBounds.Width <= Width || transport.Top <= 0 || lyricFont != face ||
                    passMouse || Math.Abs(Opacity - .8) > .01 || !SlideMoving)
                    throw new InvalidOperationException("Rebound must extend beyond the owner without stretching the text");
                NativeRect area;
                if (edge == null || !GetWindowRect(edge.Handle, out area) ||
                    area.Bottom != Top + SpringBounds.Bottom || area.Top != Top || area.Left >= Left)
                    throw new InvalidOperationException("The layered window did not extend past the owner");
                RefreshVisibility(outside, at + 539, false);
                if (!SlideMoving) throw new InvalidOperationException("Shortened spring return");
                RefreshVisibility(outside, at + 540, false);
                if (SlideMoving || SpringActive || transport.Top != 0 || Bounds != home ||
                    !GetWindowRect(edge.Handle, out area) || area.Bottom != Bottom || area.Left != Left)
                    throw new InvalidOperationException("Restore fractional edges and controls at 340 ms");
                at += 1000;
            }
            Console.WriteLine("Spring windup, real layered bounds, fixed font and landing passed at 75%, 150%, 100%.");
            CheckSpringPixels(at);
            CheckSpringDrag(at + 2000);
            CheckTopShade(at + 3000);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

        private void CheckExpandedButtonFrames()
        {
            int errors = 0;
            var pointer = hoverPointer;
            var shift = shiftHeld;
            shiftHeld = () => true;
            hoverPointer = () => PointToScreen(new Point(transport.Left + transport.Width / 2, transport.Height / 2));
            var lens = ActiveLens;
            foreach (var button in new[] { previous, transport, nextSong })
            {
                button.Enabled = true;
                if (!button.Focus()) throw new InvalidOperationException("Test could not focus a playback button");
                foreach (string stage in new[] { "focus", "keyboard", "default", "hot", "pressed", "disabled", "reenabled" })
                {
                    // WM_UPDATEUISTATE sets or clears UISF_HIDEFOCUS without moving the user's mouse.
                    if (stage == "focus") SendMessage(button.Handle, 0x0128, new IntPtr(0x10001), IntPtr.Zero);
                    if (stage == "keyboard")
                    {
                        SendMessage(button.Handle, 0x0128, new IntPtr(0x10002), IntPtr.Zero);
                        if (!button.KeyboardFocus) throw new InvalidOperationException("Keyboard focus cue missing");
                    }
                    if (stage == "default") button.NotifyDefault(true);
                    var mid = new IntPtr(button.Height / 2 * 65536 + button.Width / 2);
                    if (stage == "hot") SendMessage(button.Handle, 0x0200, IntPtr.Zero, mid); // WM_MOUSEMOVE
                    if (stage == "pressed") SendMessage(button.Handle, 0x0201, new IntPtr(1), mid); // WM_LBUTTONDOWN
                    if (stage == "disabled") { button.Capture = false; button.Enabled = false; }
                    if (stage == "reenabled") button.Enabled = true;
                    if (!button.Visible) throw new InvalidOperationException("Lost expanded button");
                    Refresh();
                    Thread.Sleep(45);
                    using (var face = new Bitmap(button.Width, button.Height))
                    using (var g = Graphics.FromImage(face))
                    {
                        g.CopyFromScreen(PointToScreen(button.Location), Point.Empty, face.Size);
                        int dark = 0;
                        for (int y = 0; y < face.Height; y++)
                        for (int x = 0; x < face.Width; x++)
                        {
                            if (x != 0 && x != face.Width - 1 && y != 0 && y != face.Height - 1) continue;
                            if (!Region.IsVisible(button.Left + x, button.Top + y)) continue;
                            int material = lens == null ? BackColor.R : lens.Surface.GetPixel(button.Left + x, button.Top + y).R;
                            int expected = y < topLight.Length ? (material * topLight[y] + 127) / 255 : material;
                            if (Math.Abs(face.GetPixel(x, y).R - expected) > 3) dark++;
                        }
                        if (dark > 0) Console.WriteLine("Expanded button x={0} size={1}x{2} focus={3} {4}: {5} unexpected edge pixels.",
                            button.Left, face.Width, face.Height, button.Focused, stage, dark);
                        errors += dark;
                    }
                }
                button.NotifyDefault(false);
            }
            hoverPointer = pointer;
            shiftHeld = shift;
            if (errors != 0) throw new InvalidOperationException("Unexpected frame on expanded playback controls");
            Console.WriteLine("Expanded buttons on {0}: 3 controls x 7 states, zero unexpected edge pixels.", lens == null ? "solid" : "glass");
        }

        private void CheckTopShade(double at)
        {
            int[] reference = { 0, 29, 64, 101, 135, 166, 192, 213, 229, 241, 249, 254, 255 };
            var profile = TopLightProfile(75);
            if (profile.Length != reference.Length) throw new InvalidOperationException("Rim height");
            for (int i = 0; i < reference.Length; i++)
                if (profile[i] != reference[i]) throw new InvalidOperationException("Rim reference row " + i);

            bool buttons = View.ShowTransport;
            View.ShowTransport = true;
            View.Alpha = 100;
            View.Zoom = 150;
            ApplyAppearance(true);
            lastLine = "";
            BackColor = Color.FromArgb(224, 227, 232);
            var inside = new Point(Left + Width / 2, Bottom - 3);
            var outside = new Point(Right + 30, Bottom);
            int rows = topLight.Length;
            using (var pixels = new Bitmap(Width, rows + 1))
            using (var g = Graphics.FromImage(pixels))
            {
                Action<string> check = stage =>
                {
                    Refresh();
                    Thread.Sleep(60);
                    g.CopyFromScreen(Location, Point.Empty, pixels.Size);
                    foreach (int x in new[] { Width / 3, transport.Left, transport.Right - 1 })
                    for (int y = 0; y <= rows; y++)
                    {
                        int expected = y < rows && Top == screenTop ? topLight[y] : 255;
                        var c = pixels.GetPixel(x, y);
                        if (Math.Abs(c.R - 224 * expected / 255.0) > 2 ||
                            Math.Abs(c.G - 227 * expected / 255.0) > 2 || Math.Abs(c.B - 232 * expected / 255.0) > 2)
                            throw new InvalidOperationException(String.Format(
                                "Rim {0} at {1},{2}: {3}, expected gain {4}", stage, x, y, c, expected));
                    }
                };
                check("rest");
                RefreshVisibility(inside, at, false);
                RefreshVisibility(inside, at + 80, false);
                check("exit");
                RefreshVisibility(inside, at + 180, false);
                RefreshVisibility(outside, at + 200, false);
                RefreshVisibility(outside, at + 286, false);
                check("return");
                // Test the interval BEFORE WM_PAINT. A moved child HWND can copy its old
                // black top row down the screen even when a forced Refresh looks correct.
                int oldOffset = slidePixels;
                RefreshVisibility(outside, at + 294, false);
                Thread.Sleep(40);
                g.CopyFromScreen(Location, Point.Empty, pixels.Size);
                int dy = oldOffset - slidePixels;
                int body = pixels.GetPixel(Width / 3, dy).R;
                int logo = pixels.GetPixel(transport.Left + 1, dy).R;
                Console.WriteLine("Return before repaint: delta {0}px, body {1}, logo background {2}.", dy, body, logo);
                check("return after repaint");
                RefreshVisibility(outside, at + 353, false);
                check("rebound");
                foreach (int x in new[] { Px(6), Width - 1 - Px(6) })
                    if (pixels.GetPixel(x, 1).R > 224 * topLight[1] / 255 + 3)
                        throw new InvalidOperationException("Unshaded spring shoulder at " + x);
                RefreshVisibility(outside, at + 540, false);
                check("landing");
                SetCompactControlsOpen(true);
                SettleTransportInFixture();
                transport.Enabled = true;
                Activate();
                transport.Focus();
                // Show keyboard focus cues as after pressing Tab (WM_CHANGEUISTATE, UIS_CLEAR).
                var cues = Message.Create(Handle, 0x0127, new IntPtr(0x10002), IntPtr.Zero);
                WndProc(ref cues);
                BackColor = Color.FromArgb(58, 47, 32);
                CheckExpandedButtonFrames();
                BackColor = Color.FromArgb(224, 227, 232);
                transport.Focus();
                Console.WriteLine("Transport has keyboard focus: {0}.", transport.Focused);
                transport.NotifyDefault(true);
                SetCompactControlsOpen(false);
                SettleTransportInFixture();
                if (transport.Visible || previous.Visible || nextSong.Visible ||
                    WindowFromPoint(PointToScreen(new Point(transport.Left + transport.Width / 2, transport.Height / 2))) != Handle)
                    throw new InvalidOperationException("Collapsed logo must belong to the island");
                Refresh();
                Thread.Sleep(50);
                using (var face = new Bitmap(transport.Width, transport.Height))
                using (var scan = Graphics.FromImage(face))
                {
                    scan.CopyFromScreen(PointToScreen(transport.Location), Point.Empty, face.Size);
                    int border = 0;
                    for (int y = rows; y < face.Height; y++)
                        if (face.GetPixel(0, y).R < 220 || face.GetPixel(face.Width - 1, y).R < 220) border++;
                    for (int x = 1; x < face.Width - 1; x++)
                        if (face.GetPixel(x, face.Height - 1).R < 220) border++;
                    Console.WriteLine("Collapsed logo after button focus: {0} dark border samples.", border);
                    if (border != 0 || Math.Abs(logo - body) > 2)
                        throw new InvalidOperationException("Logo seam or default button frame");
                }
                transport.NotifyDefault(false);
                RefreshTransport();
                at += 700;
                RefreshVisibility(inside, at, false);
                for (int ms = 10; ms <= 80; ms += 10)
                {
                    RefreshVisibility(inside, at + ms, false);
                    check("retract " + ms);
                }
                RefreshVisibility(outside, at + 80, false);
                for (int ms = 10; ms <= 340; ms += 10)
                {
                    RefreshVisibility(outside, at + 80 + ms, false);
                    check("reverse " + ms);
                }
                Console.WriteLine("Both logo edges matched the screen gradient in 42 exit and reversal samples.");
                Top += Px(50);
                check("away from screen edge");
            }
            Console.WriteLine("Rim: 13 reference rows, body and logo RGB at {0}px ({1} rows), both rebound shoulders and undocking passed.", Height, rows);
            View.ShowTransport = buttons;
            View.Zoom = 100;
            View.Alpha = 80;
            ApplyAppearance(true);
        }

        private void CheckSpringDrag(double at)
        {
            var inside = new Point(Left + Width / 2, Top + 10);
            var outside = new Point(Right + 30, Bottom);
            RefreshVisibility(inside, at, false);
            RefreshVisibility(inside, at + 180, false);
            RefreshVisibility(outside, at + 200, false);
            RefreshVisibility(outside, at + 353, false);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, Width / 2, 10, 0));
            if (!dragging || !Capture || !SlideMoving || slidePixels >= 0)
                throw new InvalidOperationException("Grab the island during overshoot");
            RefreshVisibility(inside, at + 540, false);
            if (SlideMoving || !dragging || !Capture || passMouse || SpringActive || transport.Top != 0)
                throw new InvalidOperationException("The island must land while dragged without losing mouse capture");
            Capture = false;
            Console.WriteLine("Rebound completed while dragging, capture retained and controls restored.");
        }

        private void CheckSpringGlass()
        {
            if (!SlideMoving || spring.Duration != 340)
                throw new InvalidOperationException("Glass must start a complete return");
            // Hold the overshoot on the uniform part of the existing black/white stripe fixture.
            var outside = new Point(Right + 30, Bottom);
            double start = spring.Started;
            RefreshVisibility(outside, start + 153, false);
            Refresh();
            Thread.Sleep(50);
            int x = Width / 4;
            int expected = ActiveLens.Surface.GetPixel(x, Height - 3).R;
            using (var pixels = new Bitmap(1, 3))
            using (var g = Graphics.FromImage(pixels))
            {
                g.CopyFromScreen(new Point(Left + x, Bottom - 1), Point.Empty, pixels.Size);
                int body = pixels.GetPixel(0, 0).R, border = pixels.GetPixel(0, 1).R, band = pixels.GetPixel(0, 2).R;
                Console.WriteLine("Spring glass: lens {0}, body {1}, seam {2}, overflow {3}.", expected, body, border, band);
                if (Math.Abs(body - expected) > 8 || Math.Abs(border - expected) > 8 || Math.Abs(band - expected) > 8)
                    throw new InvalidOperationException("Spring glass must cover both sides of the owner boundary");
            }
            RefreshVisibility(outside, start + 340, false);
            if (motionSource == null || motionSource.Edge == IntPtr.Zero || motionSource.Edge != edge.Handle)
                throw new InvalidOperationException("The visible edge must be excluded from capture");
            if (SpringActive || SlideMoving || ActiveLens == null || Opacity < .99)
                throw new InvalidOperationException("Lost the material on landing");
            Refresh();
            Thread.Sleep(60);
            using (var strip = new Bitmap(1, topLight.Length + 1))
            using (var g = Graphics.FromImage(strip))
            {
                g.CopyFromScreen(Left + x, Top, 0, 0, strip.Size);
                int error = 0;
                for (int y = 0; y < strip.Height; y++)
                {
                    int gain = y < topLight.Length ? topLight[y] : 255;
                    int target = (ActiveLens.Surface.GetPixel(x, y).R * gain + 127) / 255;
                    error = Math.Max(error, Math.Abs(strip.GetPixel(0, y).R - target));
                }
                Console.WriteLine("Docked glass: {0} rows, maximum red error {1}.", topLight.Length, error);
                if (error > 2) throw new InvalidOperationException("Glass rim must shade the final material once");
            }
            if (!View.ShowTransport || transport.Visible)
                throw new InvalidOperationException("Expected the inline logo on glass");
            using (var face = new Bitmap(transport.Width, transport.Height))
            using (var g = Graphics.FromImage(face))
            {
                g.CopyFromScreen(PointToScreen(transport.Location), Point.Empty, face.Size);
                int error = 0;
                for (int row = 0; row < face.Height; row++)
                for (int col = 0; col < face.Width; col++)
                {
                    if (col > 0 && col < face.Width - 1 && row < face.Height - 1) continue;
                    int gain = row < topLight.Length ? topLight[row] : 255;
                    int target = (ActiveLens.Surface.GetPixel(transport.Left + col, row).R * gain + 127) / 255;
                    error = Math.Max(error, Math.Abs(face.GetPixel(col, row).R - target));
                }
                Console.WriteLine("Glass logo sides and bottom: maximum red error {0}.", error);
                if (error > 2) throw new InvalidOperationException("Unexpected frame around the glass logo");
            }
            SetCompactControlsOpen(true);
            SettleTransportInFixture();
            Activate();
            CheckExpandedButtonFrames();
            SetCompactControlsOpen(false);
            SettleTransportInFixture();
        }

        private void CheckSpringPixels(double at)
        {
            // The only pixels read belong to this test's solid backing window and island.
            var inside = new Point(Left + Width / 2, Bottom - 3);
            var outside = new Point(Right + 30, Bottom);
            var probe = new Point(inside.X, Bottom + 1);
            using (var backing = new Form { FormBorderStyle = FormBorderStyle.None, TopMost = true,
                ShowInTaskbar = false, BackColor = Color.White, StartPosition = FormStartPosition.Manual,
                Bounds = Rectangle.Inflate(Bounds, Px(20), Px(20)) })
            using (var pixel = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(pixel))
            {
                backing.Show();
                backing.Refresh();
                BringToFront();
                BackColor = Color.White;
                Refresh();
                Thread.Sleep(60);
                using (var row = new Bitmap(Width, 1))
                using (var scan = Graphics.FromImage(row))
                {
                    scan.CopyFromScreen(Location, Point.Empty, row.Size);
                    if (Math.Abs(row.GetPixel(Width / 2, 0).R - 51) > 3)
                        throw new InvalidOperationException("Black rim must preserve 80% owner opacity");
                    foreach (int end in new[] { 0, Width - 1 })
                    {
                        int partial = 0;
                        for (int x = 0; x < Px(8); x++)
                        {
                            int value = row.GetPixel(Math.Abs(end - x), 0).R;
                            if (value > 56 && value < 250) partial++;
                        }
                        if (partial == 0) throw new InvalidOperationException("Missing antialiased rim at " + end);
                    }
                    Console.WriteLine("White rim on white: 80% opacity and both fractional edges passed.");
                }
                BackColor = Color.Black;
                Func<int> red = () =>
                {
                    Refresh();
                    Thread.Sleep(50);
                    if (WindowFromPoint(probe) != backing.Handle)
                        throw new InvalidOperationException("Rebound band must pass hits to the backing window");
                    g.CopyFromScreen(probe, Point.Empty, pixel.Size);
                    return pixel.GetPixel(0, 0).R;
                };
                RefreshVisibility(inside, at, false);
                RefreshVisibility(inside, at + 36, false);
                int pressed = red();
                RefreshVisibility(inside, at + 180, false);
                int hidden = red();
                RefreshVisibility(outside, at + 200, false);
                RefreshVisibility(outside, at + 353, false);
                int rebound = red();
                // The shoulder also grows inside the rectangular client, beyond the resting hit region.
                var shoulder = new Point(Left + Px(6), Top + Px(12));
                var hit = WindowFromPoint(shoulder);
                g.CopyFromScreen(shoulder, Point.Empty, pixel.Size);
                int side = pixel.GetPixel(0, 0).R;
                Console.WriteLine("Spring shoulder on white: red {0}, hit passes through {1}.", side, hit == backing.Handle);
                if (hit != backing.Handle || Math.Abs(side - 51) > 12)
                    throw new InvalidOperationException("The widened shoulder must stay visible and click-through");
                RefreshVisibility(outside, at + 540, false);
                int settled = red();
                Console.WriteLine("Spring band on white, 80% black: windup {0}, hidden {1}, rebound {2}, settled {3}.",
                    pressed, hidden, rebound, settled);
                if (Math.Abs(pressed - 51) > 12 || hidden < 240 || Math.Abs(rebound - 51) > 12 || settled < 240)
                    throw new InvalidOperationException("Missing spring overflow or residual after settling");
                // At 100% alpha the owner only becomes a layered window when hover starts.
                View.Alpha = 100;
                ApplyVisibility();
                probe = new Point(inside.X, Top + Height / 4);
                lastLine = "";
                at += 800;
                RefreshVisibility(inside, at, false);
                RefreshVisibility(inside, at + 36, false);
                int opaque = red();
                RefreshVisibility(inside, at + 80, false);
                int moving = red();
                RefreshVisibility(inside, at + 180, false);
                hidden = red();
                Console.WriteLine("Spring body on white, 100% black: windup {0}, retract {1}, hidden {2}.", opaque, moving, hidden);
                if (opaque > 12 || moving > 12 || hidden < 240)
                    throw new InvalidOperationException("Default opacity must remain opaque until clipped");
                RefreshVisibility(outside, at + 200, false);
                RefreshVisibility(outside, at + 540, false);
                View.Alpha = 80;
                ApplyVisibility();
                UpdateText();
            }
        }
    }
}
#endif
