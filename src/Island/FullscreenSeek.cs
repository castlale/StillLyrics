using System;
using System.Drawing;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private sealed partial class FullscreenLyrics
        {
            private bool seekHover;
            private long seekErrorUntil;
            private int SeekY { get { return footer.Bottom - U(98); } }

            // Use the visible line for positioning, with a larger hit target at both ends.
            internal Rectangle SeekBounds
            {
                get { return new Rectangle(footer.Left, SeekY - U(15), footer.Width, U(15) * 2 + 1); }
            }

            private bool OverTimeline(Point p)
            {
                return song != null && duration > 0 && Rectangle.Inflate(SeekBounds, U(10), 0).Contains(p);
            }

            private void SetSeekHover(bool hot)
            {
                if (hot == seekHover) return;
                seekHover = hot;
                Cursor = hot ? Cursors.Hand : Cursors.Default;
                Invalidate(Rectangle.Inflate(SeekBounds, U(13), 0));
            }

            internal void SeekFailed()
            {
                seekErrorUntil = island.clock.ElapsedMilliseconds + 3000;
                Invalidate(footer);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || !OverTimeline(e.Location) ||
                    island.pendingSeek != null || island.notice.Active || !song.SameRecording(island.track)) return;
                seekErrorUntil = 0;
                island.scrubTrack = song;
                Capture = true;
                SetSeekHover(true);
                island.PreviewSeek(e.X);
                Invalidate(Rectangle.Inflate(footer, U(13), 0));
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (island.scrubTrack != null) island.PreviewSeek(e.X);
                else SetSeekHover(OverTimeline(e.Location));
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (island.scrubTrack == null) SetSeekHover(false);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left || island.scrubTrack == null) return;
                if (!Capture) { CancelDrag(); return; }
                island.PreviewSeek(e.X);
                island.CommitSeek();
                SetSeekHover(OverTimeline(e.Location));
                Invalidate(Rectangle.Inflate(footer, U(13), 0));
            }

            private void CancelDrag()
            {
                if (island.scrubTrack == null) return;
                island.CancelScrub();
                SetSeekHover(false);
                if (island.closed || Disposing) return;
                island.UpdateText();
                Invalidate(Rectangle.Inflate(footer, U(13), 0));
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (!Capture) CancelDrag();
            }

            protected override void OnDeactivate(EventArgs e)
            {
                CancelDrag();
                base.OnDeactivate(e);
            }
        }
    }
}
