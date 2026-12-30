using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private Playback scrubTrack, pendingSeek;
        private int seekSeconds;
        private long confirmSeekBy;
        private bool usedDesktopSlider;
        private CancellationTokenSource sendingSeek;
        private Func<Playback, int, CancellationToken, Task<bool>> seekPlayer = BackgroundPlayback.SeekSession;
        private Func<Playback, int, CancellationToken, bool> seekSlider = SpotifyBar.Seek;

        private bool OverScale(Point point)
        {
            return !moving && !notice.Active && track != null && track.Duration > 0 &&
                ProgressBounds.Contains(point.X, point.Y + slidePixels);
        }

        private void PreviewSeek(int x)
        {
            if (scrubTrack == null) return;
            CancelRehearsal();
            var bar = fullscreen == null ? ProgressBounds : fullscreen.SeekBounds;
            double fraction = (x - bar.Left) / (double)Math.Max(1, bar.Width);
            seekSeconds = (int)Math.Round(scrubTrack.Duration * Math.Max(0, Math.Min(1, fraction)));
            if (fullscreen == null) UpdateProgress();
            else if (elapsedSeconds != seekSeconds) UpdateText();
        }

        private void ReleaseScrub()
        {
            // Releasing capture can synchronously dispatch MouseCaptureChanged.
            scrubTrack = null;
            Control owner = fullscreen == null ? (Control)this : fullscreen;
            if (owner.Capture) owner.Capture = false;
        }

        private void CancelScrub()
        {
            if (scrubTrack == null) return;
            ReleaseScrub();
            UpdateProgress();
        }

        private void CommitSeek()
        {
            var item = scrubTrack;
            ReleaseScrub();
            if (item == null || !item.SameRecording(track) || notice.Active) { UpdateProgress(); return; }
            pendingSeek = item;
            SendSeek(false);
        }

        private async void SendSeek(bool desktop)
        {
            var item = pendingSeek;
            usedDesktopSlider = desktop;
            confirmSeekBy = 0;
            int target = seekSeconds;
            using (var request = new CancellationTokenSource(3500))
            {
                sendingSeek = request;
                var token = request.Token;
                bool accepted = await DeliverSeek(() => desktop
                    ? Task.FromResult(seekSlider(item, target, token))
                    : seekPlayer(item, target, token), token);
                if (closed || sendingSeek != request || pendingSeek != item) return;
                sendingSeek = null;
                if (accepted)
                {
                    confirmSeekBy = clock.ElapsedMilliseconds + 4500;
                    nextRead = 0;
                }
                else if (!desktop) SendSeek(true);
                else EndSeek(token.IsCancellationRequested ? "Spotify 跳播请求超时，已恢复播放器报告的位置。" :
                    "Spotify 未接受跳播，请检查当前播放设备是否允许调节进度。");
            }
        }

        // UI Automation may block before the player even receives the request.
        // Release the dial on cancellation and observe any late worker exception.
        internal static async Task<bool> DeliverSeek(Func<Task<bool>> send, CancellationToken token)
        {
            var worker = Task.Run(async () =>
            {
                try { return !token.IsCancellationRequested && await send().ConfigureAwait(false); }
                catch (Exception) { return false; }
            });
            await Task.WhenAny(worker, Task.Delay(Timeout.Infinite, token)).ConfigureAwait(false);
            return !token.IsCancellationRequested && await worker.ConfigureAwait(false);
        }

        private void CheckSeekConfirmation()
        {
            if (replay != null && replay.ConfirmedAt >= 0) CheckRehearsalEnd();
            if (pendingSeek == null || confirmSeekBy == 0 || clock.ElapsedMilliseconds < confirmSeekBy) return;
            // Do not rewind a second time when the player never confirmed a replay.
            if (replay != null) EndSeek(null);
            else if (!usedDesktopSlider) SendSeek(true);
            else EndSeek("未收到 Spotify 的进度确认，已恢复播放器报告的位置。");
        }

        private void EndSeek(string message)
        {
            if (replay != null && replay.ConfirmedAt < 0) replay = null;
            var request = sendingSeek;
            sendingSeek = null;
            if (request != null) request.Cancel();
            pendingSeek = null;
            confirmSeekBy = 0;
            UpdateProgress();
            if (message != null)
            {
                if (fullscreen != null) { fullscreen.SeekFailed(); UpdateText(); }
                else tray.ShowBalloonTip(2500, "Spotify 播放进度", message, ToolTipIcon.Info);
            }
        }

        private void ObserveSeek(Playback latest)
        {
            if (scrubTrack != null && !scrubTrack.SameRecording(latest)) CancelScrub();
            if (AwaitingReplayConfirmation(latest)) return;
            if (pendingSeek == null) return;
            if (!pendingSeek.SameRecording(latest)) EndSeek(null);
            else if (confirmSeekBy != 0 && latest.Position >= seekSeconds - 2 &&
                latest.Position <= seekSeconds + (latest.Playing ? 6 : 2))
            {
                playbackClock.Clear();
                EndSeek(null);
            }
        }
    }
}
