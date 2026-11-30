using System;
using System.Drawing;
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
        private Func<Playback, int, Task<bool>> seekPlayer = BackgroundPlayback.SeekSession;
        private Func<Playback, int, bool> seekSlider = SpotifyBar.Seek;

        private bool OverScale(Point point)
        {
            return !moving && !notice.Active && track != null && track.Duration > 0 &&
                ProgressBounds.Contains(point);
        }

        private void PreviewSeek(int x)
        {
            if (scrubTrack == null) return;
            var bar = ProgressBounds;
            double fraction = (x - bar.Left) / (double)Math.Max(1, bar.Width);
            seekSeconds = (int)Math.Round(scrubTrack.Duration * Math.Max(0, Math.Min(1, fraction)));
            UpdateProgress();
        }

        private void CancelScrub()
        {
            if (scrubTrack == null) return;
            scrubTrack = null;
            if (Capture) Capture = false;
            UpdateProgress();
        }

        private void CommitSeek()
        {
            var item = scrubTrack;
            scrubTrack = null;
            Capture = false;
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
            bool accepted;
            try { accepted = desktop ? await Task.Run(() => seekSlider(item, target)) :
                await Task.Run(() => seekPlayer(item, target)); }
            catch (Exception) { accepted = false; }
            if (closed || pendingSeek != item) return;
            if (accepted)
            {
                confirmSeekBy = clock.ElapsedMilliseconds + 4500;
                nextRead = 0;
            }
            else if (!desktop) SendSeek(true);
            else EndSeek("Spotify 未接受跳播，请检查当前播放设备是否允许调节进度。");
        }

        private void CheckSeekConfirmation()
        {
            if (pendingSeek == null || confirmSeekBy == 0 || clock.ElapsedMilliseconds < confirmSeekBy) return;
            if (!usedDesktopSlider) SendSeek(true);
            else EndSeek("未收到 Spotify 的进度确认，已恢复播放器报告的位置。");
        }

        private void EndSeek(string message)
        {
            pendingSeek = null;
            confirmSeekBy = 0;
            UpdateProgress();
            if (message != null) tray.ShowBalloonTip(2500, "Spotify 播放进度", message, ToolTipIcon.Info);
        }

        private void ObserveSeek(Playback latest)
        {
            if (scrubTrack != null && !scrubTrack.SameRecording(latest)) CancelScrub();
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
