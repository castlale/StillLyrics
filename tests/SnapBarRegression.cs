using System;
using System.Drawing;
using System.Net.Http;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        internal static void CheckSnapBar(string path)
        {
            var monitor = new Rectangle(0, 0, 2560, 1440);
            var work = new Rectangle(0, 32, 2560, 1408);
            var bar = new Rectangle(0, 32, 2560, 360);
            var dock = new Rectangle(968, 0, 624, 75);
            if (!SnapBar.CoversIsland(dock, monitor, work, bar) ||
                SnapBar.CoversIsland(dock, monitor, work, work) ||
                SnapBar.CoversIsland(dock, monitor, work, new Rectangle(980, 32, 200, 160)) ||
                SnapBar.CoversIsland(new Rectangle(968, 392, 624, 75), monitor, work, bar))
                throw new InvalidOperationException("Snap bar: top taskbar, full-screen, flyout or floating island");
            monitor.Offset(-2560, -300);
            dock.Offset(-2560, -300);
            if (SnapBar.CoversIsland(dock, monitor, monitor, bar) ||
                !SnapBar.CoversIsland(dock, monitor, monitor, new Rectangle(-2560, -300, 2560, 540)))
                throw new InvalidOperationException("Snap bar: scaled or secondary display");

            using (var client = new HttpClient(new OfflineCatalog()))
            using (var island = new Island(path, new CatalogHttp(client)))
            {
                island.View.DockTop = true;
                island.View.HidePaused = false;
                island.ApplyAppearance(true);
                var home = island.Bounds;
                // Keep the pointer outside so ordinary hover hiding cannot satisfy the test.
                var outside = new Point(home.Left - 8, home.Top + 8);
                var inside = new Point(home.Left + home.Width / 2, home.Top + 10);
                bool occupied = false, shift = false;
                island.snapBarOverlaps = bounds => occupied && bounds == home;
                island.hoverPointer = () => outside;
                island.shiftHeld = () => shift;
                island.Show();
                Application.DoEvents();
                island.timer.Stop();
                island.animationsAllowed = true;
                double now = island.clock.Elapsed.TotalMilliseconds;
                Action<Point, bool, string> check = (cursor, visible, step) =>
                {
                    island.RefreshVisibility(cursor, ++now, false);
                    if (island.SlideMoving) island.RefreshVisibility(cursor, now += visible ? 340 : 180, false);
                    if (island.Visible != visible || island.SlideMoving || island.Bounds != home)
                        throw new InvalidOperationException("Snap bar: " + step);
                };

                foreach (bool hover in new[] { false, true })
                {
                    island.View.HoverHide = hover;
                    check(outside, true, "initially visible");
                    occupied = true;
                    island.RefreshVisibility(outside, ++now, false);
                    if (!SystemInformation.HighContrast)
                    {
                        if (!island.Visible || !island.SlideMoving || !island.passMouse)
                            throw new InvalidOperationException("Snap bar: expected spring and click-through on the first frame");
                        island.RefreshVisibility(outside, now + 36, false);
                        if (island.SpringBounds.Height != Math.Round(home.Height * 1.054))
                            throw new InvalidOperationException("Snap bar: missing windup");
                        island.RefreshVisibility(outside, now + 179, false);
                        if (!island.Visible || !island.SlideMoving)
                            throw new InvalidOperationException("Snap bar: early exit");
                    }
                    island.RefreshVisibility(outside, now += 180, false);
                    if (island.Visible || island.SlideMoving)
                        throw new InvalidOperationException("Snap bar: exit did not finish at 180 ms");
                    check(outside, false, "stay hidden");
                    occupied = false;
                    island.RefreshVisibility(outside, ++now, false);
                    if (!SystemInformation.HighContrast)
                    {
                        island.RefreshVisibility(outside, now + 153, false);
                        if (!island.Visible || !island.SlideMoving || island.SpringBounds.Height <= home.Height || island.passMouse)
                            throw new InvalidOperationException("Snap bar: missing rebound");
                    }
                    island.RefreshVisibility(outside, now += 340, false);
                    if (island.SlideMoving || island.SpringActive) throw new InvalidOperationException("Snap bar: late return");
                    check(outside, true, "return in place");
                }

                if (!SystemInformation.HighContrast)
                {
                    occupied = true;
                    island.RefreshVisibility(outside, ++now, false);
                    island.RefreshVisibility(outside, now += 115, false);
                    var mid = island.SpringBounds;
                    occupied = false;
                    // The bar recedes but the pointer is still on the island:
                    // keep the exact same exit instead of starting a second one.
                    island.RefreshVisibility(inside, now, false);
                    if (!island.SlideHiding || !island.passMouse || island.SpringBounds != mid)
                        throw new InvalidOperationException("Snap bar: interrupted hover handoff");
                    island.RefreshVisibility(outside, now, false);
                    if (!island.Visible || !island.SlideMoving || island.SpringBounds != mid || island.passMouse)
                        throw new InvalidOperationException("Snap bar: jump during reversal");
                    check(outside, true, "recover from reversal");
                }
                island.animationsAllowed = false;
                occupied = true;
                island.RefreshVisibility(outside, ++now, false);
                if (island.Visible || island.SlideMoving) throw new InvalidOperationException("Snap bar: reduced motion");
                occupied = false;
                check(outside, true, "restore without animation");
                island.animationsAllowed = true;

                shift = occupied = true;
                check(inside, false, "Shift must not reveal controls over the bar");
                occupied = false;
                check(inside, true, "restore Shift controls");
                shift = island.View.HoverHide = false;
                island.OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, home.Width / 2, 10, 0));
                occupied = true;
                check(outside, true, "keep the island's own drag");
                if (!island.dragging || !island.Capture) throw new InvalidOperationException("Snap bar: lost drag");
                island.Capture = false;

                island.View.HidePaused = true;
                island.track = new Playback { Title = "Fixture", Artist = "Test", Playing = true };
                check(outside, false, "yield while playing");
                island.track.Playing = occupied = false;
                check(outside, false, "respect pause after dismissal");
                island.track.Playing = true;
                check(outside, true, "resume playback");
                island.Close();
            }
            Console.WriteLine("Snap bar: simulated overlap, 180/340 ms spring, click-through, reversal, reduced motion, Shift, drag and pause passed.");
        }
    }
}
