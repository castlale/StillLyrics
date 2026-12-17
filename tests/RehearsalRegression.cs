using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        internal static void CheckRehearsal()
        {
            var now = DateTimeOffset.UtcNow;
            var requested = now.AddSeconds(-5);
            if (!BackgroundPlayback.CanPauseAtEnd(14, 60, 10, now.AddSeconds(-4), requested, now) ||
                BackgroundPlayback.CanPauseAtEnd(14, 60, 8, now.AddSeconds(-6), requested, now) ||
                BackgroundPlayback.CanPauseAtEnd(14, 60, 25, now, requested, now) ||
                BackgroundPlayback.CanPauseAtEnd(14, 14, 14, now, requested, now))
                throw new InvalidOperationException("Recheck the media timeline before pausing");

            var folder = Path.Combine(Path.GetTempPath(), "StillLyrics-Rehearsal-" + Guid.NewGuid().ToString("N"));
            var offline = new OfflineCatalog();
            try
            {
                using (var client = new HttpClient(offline))
                using (var island = new Island(Path.Combine(folder, "settings.json"), new CatalogHttp(client)))
                {
                    island.Show();
                    Application.DoEvents();
                    island.timer.Stop();
                    island.TestRehearsal();
                    island.Close();
                }
                if (offline.Requests != 0) throw new InvalidOperationException("Rehearsal must not query a catalog");
                Console.WriteLine("Line replay, guarded pause, cancellation and tap calibration passed.");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        private void TestRehearsal()
        {
            Func<double, bool, Playback> sample = (position, playing) => new Playback {
                Title = "Practice", Artist = "Test", LeadArtist = "Test", Duration = 60, Position = position, Playing = playing
            };
            var other = sample(1, false);
            other.Title = "Another";
            var pin = new Edition { Lrc = "[00:10.500]First\n[00:14.500]Second\n[00:20]Last" };
            var saved = library.Choice(sample(0, false), true);
            saved.Pinned = library.Choice(other, true).Pinned = pin;
            saved.OffsetMs = 250;
            Action capture = () => { menuRecording = recording; CaptureRehearsalLine(); };
            ObservePlayback(sample(13, false));
            capture();
            ObservePlayback(sample(15.25, false));
            CalibrateLine();
            if (Library.Load(settingsPath).Choice(track, false).OffsetMs != -4750 || lastLine != "First")
                throw new InvalidOperationException("Calibrate the captured line against the click-time player position");
            ObservePlayback(other);
            CalibrateLine();
            if (CanReplayLine || choice.OffsetMs != 0) throw new InvalidOperationException("Old menu cannot calibrate a new song");

            saved.OffsetMs = 250;
            int target = -1, pauses = 0, sliders = 0;
            double boundary = -1;
            seekPlayer = (item, seconds, token) => { target = seconds; return Task.FromResult(true); };
            seekSlider = (item, seconds, token) => { Interlocked.Increment(ref sliders); return false; };
            pauseAtEnd = (item, end, requested, token) =>
            {
                boundary = end;
                Interlocked.Increment(ref pauses);
                return Task.FromResult(true);
            };
            Action<bool> start = playing =>
            {
                playbackClock.Clear();
                ObservePlayback(sample(13, playing));
                capture();
                ReplayLine();
                WaitForSeekReply();
                nextRead = long.MaxValue;
                if (target != 10 || pendingSeek == null) throw new InvalidOperationException("Replay rounds down the corrected start");
            };
            start(true);
            ObservePlayback(sample(13.2, true));
            if (pendingSeek == null) throw new InvalidOperationException("A stale pre-seek read cannot arm a pause");
            confirmSeekBy = -1;
            CheckSeekConfirmation();
            if (pendingSeek != null || replay != null || sliders != 0)
                throw new InvalidOperationException("Unconfirmed replay must not seek a second time or pause");

            start(true);
            ObservePlayback(sample(10, true));
            ObservePlayback(other);
            if (replay != null) throw new InvalidOperationException("Switching songs cancels replay");
            start(true);
            ObservePlayback(sample(10, true));
            scrubTrack = track;
            PreviewSeek(ProgressBounds.Left);
            CancelScrub();
            if (replay != null) throw new InvalidOperationException("A manual scrub supersedes the pending pause");
            start(true);
            ObservePlayback(sample(10, true));
            ObservePlayback(sample(25, true));
            if (replay != null) throw new InvalidOperationException("An external seek cancels replay");

            start(false);
            ObservePlayback(sample(10, false));
            if (replay != null || pendingSeek != null || track.Playing || pauses != 0)
                throw new InvalidOperationException("Paused positioning must not change transport state");
            start(true);
            ObservePlayback(sample(10, true));
            if (pendingSeek != null || replay == null) throw new InvalidOperationException("Missing confirmed replay");
            // Advance only the projected playhead. No real-time sleep or external seek.
            playbackClock.Clear();
            playbackClock.Observe(track, clock.ElapsedMilliseconds - 4300);
            CheckSeekConfirmation();
            CheckSeekConfirmation();
            var wait = Stopwatch.StartNew();
            while (replay != null && wait.ElapsedMilliseconds < 2500) { Application.DoEvents(); Thread.Sleep(5); }
            CheckSeekConfirmation();
            if (replay != null || pauses != 1 || boundary != 14.25)
                throw new InvalidOperationException("Pause exactly once at the corrected end");
        }
    }
}
