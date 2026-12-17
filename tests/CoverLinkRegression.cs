using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        internal void CheckCoverLink()
        {
            nextRead = long.MaxValue;
            View.HidePaused = View.HideFullscreen = View.WeChatAlerts = View.Glass = false;
            View.HoverHide = View.ShowCover = true;
            bool shift = true;
            shiftHeld = () => shift;
            int calls = 0;
            activateSpotify = () => { calls++; return Task.FromResult(true); };
            ApplyAppearance(true);
            Show();
            timer.Stop();
            coverImage = new Bitmap(10, 10);
            var home = Bounds;
            var box = CoverBounds;
            var center = new MouseEventArgs(MouseButtons.Left, 1, box.Left + box.Width / 2, box.Top + box.Height / 2, 0);
            var screen = PointToScreen(center.Location);
            RefreshVisibility(screen, 100, false);
            RefreshVisibility(screen, 500, false);
            if (Cursor != Cursors.Hand) throw new InvalidOperationException("Shift cover cursor");
            OnMouseDown(center);
            if (dragging || scrubTrack != null || !Capture || calls != 0)
                throw new InvalidOperationException("Cover click must wait for release without dragging");
            OnMouseUp(center);
            if (calls != 1 || Capture || Bounds != home) throw new InvalidOperationException("Cover activation");
            OnMouseDown(center);
            shift = false;
            OnMouseUp(center);
            shift = true;
            OnMouseDown(center);
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, box.Left - 1, center.Y, 0));
            OnMouseDown(center);
            Capture = false;
            OnMouseUp(center);
            var right = new MouseEventArgs(MouseButtons.Right, 1, center.X, center.Y, 0);
            OnMouseDown(right);
            OnMouseUp(right);
            View.ShowCover = false;
            if (OverCover(center.Location)) throw new InvalidOperationException("Hidden cover target");
            View.ShowCover = true;
            OnMouseDown(center);
            ResetCover();
            OnMouseUp(center);
            if (calls != 1 || Capture || OverCover(center.Location))
                throw new InvalidOperationException("Cancelled cover click must not activate Spotify");

            coverImage = new Bitmap(10, 10);
            shift = false;
            RefreshVisibility(screen, 700, false);
            RefreshVisibility(screen, 950, false);
            if (Visible || !passMouse) throw new InvalidOperationException("Plain cover hover must pass through");
            shift = true;
            RefreshVisibility(screen, 1000, false);
            RefreshVisibility(screen, 1080, false);
            if (animationsAllowed && slidePixels > 0 && !OverCover(new Point(center.X, box.Top - slidePixels + 1)))
                throw new InvalidOperationException("Moving cover hit test");
            RefreshVisibility(screen, 1400, false);
            View.HoverHide = false;
            shift = false;
            RefreshVisibility(screen, 1500, false);
            if (Cursor == Cursors.Hand) throw new InvalidOperationException("Plain cover must not advertise a link");
            OnMouseDown(center);
            if (!dragging) throw new InvalidOperationException("Plain drag lost");
            Capture = false;
            shift = true;
            View.ShowTransport = false;
            OnMouseDown(center);
            OnMouseUp(center);
            if (calls != 2 || dragging || Capture) throw new InvalidOperationException("Independent cover shortcut");
            Console.WriteLine("Shift cover activation, cancellation, capture loss, track reset, hover, drag and moving hit tests passed.");
            Close();
        }
    }
}
