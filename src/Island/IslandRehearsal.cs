using System;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private Lyrics menuLyrics;
        private Line menuLine, menuNextLine;
        private Replay replay;
        private Func<Playback, double, DateTimeOffset, CancellationToken, Task<bool>> pauseAtEnd = BackgroundPlayback.PauseIfCurrent;

        private sealed class Replay
        {
            internal Playback Item;
            internal DateTimeOffset Requested;
            internal double End, ConfirmedPosition, LastPosition;
            internal long ConfirmedAt = -1;
            internal CancellationTokenSource Pausing;
        }

        private void CaptureRehearsalLine()
        {
            menuLine = menuNextLine = null;
            menuLyrics = UsingLive || View.InfoOnly ? null : lyrics;
            if (menuLyrics != null) menuLine = menuLyrics.CurrentAndNext(LyricPosition(), out menuNextLine);
        }

        private bool CanCalibrateLine
        {
            get
            {
                return CurrentSongMenu && !closed && track != null && !UsingLive && !View.InfoOnly &&
                    menuLyrics == lyrics && menuLine != null && !string.IsNullOrWhiteSpace(menuLine.Text) &&
                    pendingSeek == null && scrubTrack == null && !sendingControl && !expectedPlaying.HasValue &&
                    misses == 0 && clock.ElapsedMilliseconds - lastReadAt <= 3500 &&
                    !playbackClock.WaitingForTrack(clock.ElapsedMilliseconds);
            }
        }

        private bool ReplayRange(out double start, out double end)
        {
            start = end = 0;
            return CanCalibrateLine && Rehearsal.TryRange(menuLine, menuNextLine,
                choice == null ? 0 : choice.OffsetMs, track.Duration, out start, out end);
        }

        private bool CanReplayLine
        {
            get { double start, end; return ReplayRange(out start, out end); }
        }

        private void CalibrateLine()
        {
            int correction;
            if (!CanCalibrateLine || !Rehearsal.TryCalibrate(menuLine,
                playbackClock.Position(clock.ElapsedMilliseconds), out correction)) return;
            CancelRehearsal();
            EnsureOwnChoice();
            choice.OffsetMs = correction;
            Save();
            UpdateText();
        }

        private void ReplayLine()
        {
            double start, end;
            if (!ReplayRange(out start, out end)) return;
            CancelRehearsal();
            seekSeconds = (int)Math.Floor(start);
            // Paused tracks only move the playhead. Never arm a pause near the next track.
            if (track.Playing && track.Position >= seekSeconds + .5 && end < track.Duration - .5)
                replay = new Replay { Item = track, Requested = DateTimeOffset.UtcNow, End = end };
            pendingSeek = track;
            UpdateProgress();
            SendSeek(false);
        }

        private void CancelRehearsal()
        {
            var previous = replay;
            replay = null;
            if (previous == null) return;
            if (previous.Pausing != null) previous.Pausing.Cancel();
            if (pendingSeek == previous.Item) EndSeek(null);
        }

        // A stale read may satisfy an ordinary seek's broad tolerance. Require evidence
        // of an actual rewind before allowing a future pause on the user's player.
        private bool AwaitingReplayConfirmation(Playback latest)
        {
            var state = replay;
            if (state == null) return false;
            if (!state.Item.SameRecording(latest) || !latest.Playing)
            {
                CancelRehearsal();
                return false;
            }
            long now = clock.ElapsedMilliseconds;
            if (state.ConfirmedAt < 0)
            {
                if (confirmSeekBy == 0 || latest.Position >= state.Item.Position - .15) return true;
                if (latest.Position < seekSeconds - .5 || latest.Position > seekSeconds + 1.5 ||
                    latest.Position >= state.End || now >= confirmSeekBy)
                {
                    CancelRehearsal();
                    return false;
                }
                state.ConfirmedAt = now;
                state.ConfirmedPosition = latest.Position;
            }
            double expected = state.ConfirmedPosition + (now - state.ConfirmedAt) / 1000.0;
            if (latest.Position < state.LastPosition || Math.Abs(latest.Position - expected) > 1.25)
                CancelRehearsal();
            state.LastPosition = latest.Position;
            return false;
        }

        private async void CheckRehearsalEnd()
        {
            var state = replay;
            if (state == null || state.ConfirmedAt < 0 || state.Pausing != null) return;
            long now = clock.ElapsedMilliseconds;
            double position = playbackClock.Position(now);
            if (closed || !state.Item.SameRecording(track) || !track.Playing || misses != 0 ||
                now - lastReadAt > 1500 || scrubTrack != null || pendingSeek != null || position > state.End + .75)
            {
                CancelRehearsal();
                return;
            }
            if (position < state.End) return;
            using (var request = new CancellationTokenSource(1200))
            {
                state.Pausing = request;
                bool accepted;
                try { accepted = await Task.Run(() => pauseAtEnd(state.Item, state.End, state.Requested, request.Token)); }
                catch (Exception) { accepted = false; }
                if (replay != state) return;
                replay = null;
                if (accepted && !closed) nextRead = 0;
            }
        }
    }
}
