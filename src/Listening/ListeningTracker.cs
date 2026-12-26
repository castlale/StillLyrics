using System;

namespace StillLyrics
{
    // Called on the island thread. Persist cumulative snapshots, never deltas:
    // a checkpoint, pause and shutdown may all describe the same play.
    internal sealed class ListeningTracker
    {
        private const long MaxGap = 4000, Checkpoint = 15000;
        private readonly Action<ListenEntry> save;
        private Playback recording;
        private string id;
        private long counted, saved, anchor, position, allowance;
        private DateTime endUtc;
        private bool playing;

        internal ListeningTracker(Action<ListenEntry> save)
        {
            if (save == null) throw new ArgumentNullException("save");
            this.save = save;
        }

        internal void Observe(Playback item, long monotonicMs, DateTime utcNow)
        {
            if (item == null || monotonicMs < 0 || utcNow.Kind != DateTimeKind.Utc ||
                utcNow.Ticks <= MaxGap * TimeSpan.TicksPerMillisecond || !Valid(item.Title) || !Valid(item.Artist) ||
                (!string.IsNullOrWhiteSpace(item.LeadArtist) && !Valid(item.LeadArtist)) ||
                item.Duration <= 0 || double.IsNaN(item.Position) || item.Position < 0 ||
                item.Position > item.Duration + 1.0)
            {
                Stop();
                return;
            }

            long current = (long)Math.Round(Math.Min(item.Position, item.Duration) * 1000);
            long elapsed = monotonicMs - anchor;
            long advance = current - position;
            bool same = item.SameRecording(recording);
            bool recent = playing && elapsed > 0 && elapsed <= MaxGap;
            long remaining = recording == null ? 0 : recording.Duration * 1000L - position;
            // Only a plausible end-to-start crossing splits a repeat. Ordinary
            // backwards seeks and a switch from fractional to whole seconds do not.
            bool endToStart = recording != null && position > recording.Duration * 500L &&
                current < item.Duration * 500L;
            bool crossed = recent && item.Playing && remaining >= 0 && endToStart &&
                Math.Abs(remaining + current - elapsed) <= 1000;
            // A stale end label can outlive the polling gap. Split the new play,
            // but only interpolate time across a confirmed continuous crossing.
            bool restarted = endToStart && Math.Abs(remaining) <= 1000 && current <= 1000;
            if (!same || crossed || restarted)
            {
                long head = crossed ? Math.Min(elapsed, current) : 0;
                if (crossed)
                    Add(Math.Min(remaining, elapsed - head), utcNow.AddMilliseconds(-head));
                Stop();
                // Playback instances can be reused and mutated between polls.
                recording = new Playback { Title = item.Title, Artist = item.Artist,
                    LeadArtist = string.IsNullOrWhiteSpace(item.LeadArtist) ? item.Artist : item.LeadArtist,
                    Duration = item.Duration, Album = item.Album, SpotifyId = item.SpotifyId };
                id = Guid.NewGuid().ToString("N");
                Add(head, utcNow);
                allowance = 1000;
            }
            else
            {
                if (string.IsNullOrEmpty(recording.SpotifyId)) recording.SpotifyId = item.SpotifyId;
                if (string.IsNullOrWhiteSpace(recording.Album)) recording.Album = item.Album;
                // Wait for movement. A frozen label cannot earn time, and a whole-
                // second label may legitimately stay unchanged across several polls.
                if (playing && item.Playing && advance == 0 && elapsed >= 0) return;
                if (recent && advance > 0 && advance <= elapsed + 1000)
                {
                    // The allowance absorbs rounding across polls, never an extra
                    // second per sample. Pausing supplies a final observed position.
                    long credit = Math.Min(elapsed, advance + (item.Playing ? allowance : 0));
                    allowance = Math.Min(1000, allowance + advance - credit);
                    Add(credit, utcNow);
                }
                else allowance = 1000;
            }
            playing = item.Playing;
            position = current;
            anchor = monotonicMs;
            if (!playing || counted - saved >= Checkpoint) Flush();
        }

        private static bool Valid(string text)
        {
            return !string.IsNullOrWhiteSpace(text) && text.Length <= 512 &&
                text.IndexOf('\n') < 0 && text.IndexOf('\r') < 0 && text.IndexOf('\0') < 0;
        }

        private void Add(long ms, DateTime utc)
        {
            if (ms <= 0) return;
            counted += ms;
            endUtc = utc;
        }

        internal void Flush()
        {
            if (counted == saved) return;
            save(new ListenEntry { Id = id, Title = recording.Title.Trim(), Artist = recording.LeadArtist.Trim(),
                Milliseconds = counted, EndUtc = endUtc });
            saved = counted;
        }

        internal void Stop()
        {
            Flush();
            recording = null;
            playing = false;
            counted = saved = 0;
        }
    }
}
