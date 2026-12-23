using System;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    internal static class PlaybackRegression
    {
        internal static void Run()
        {
            CheckClock();
            CheckClockPhases();
            CheckPause();
            CheckLateReads();
            CheckBlockedSeek();
            var duet = Sample(10);
            duet.Artist = "Singer、Other";
            duet.LeadArtist = "Singer";
            Check(BackgroundPlayback.MatchesMedia(duet, duet.Title, "Singer, Other", 180) &&
                BackgroundPlayback.MatchesMedia(duet, duet.Title, "Singer", 180) &&
                !BackgroundPlayback.MatchesMedia(duet, duet.Title, "NewLead, Singer", 180) &&
                !BackgroundPlayback.MatchesMedia(duet, duet.Title, "Singer, SomeoneElse", 180),
                "Conflicting full credits must not authorize a seek");
            var session = Sample(10.5);
            session.Artist = "Singer";
            session.Album = "First";
            Check(BackgroundPlayback.MatchingAlbum(duet, session) == "First",
                "A synchronized lead-only session can supply an album to the expanded bar");
            session.Position = 20;
            Check(BackgroundPlayback.MatchingAlbum(duet, session) == null, "Reject a stale session clock");
            session.Position = 10;
            session.Artist = "Singer、SomeoneElse";
            Check(BackgroundPlayback.MatchingAlbum(duet, session) == null, "Reject conflicting guests");
            session.Artist = "Singer";
            session.Title = "Previous";
            Check(BackgroundPlayback.MatchingAlbum(duet, session) == null, "Reject metadata after a skip");
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static Playback Sample(double position, bool playing = true)
        {
            return new Playback { Title = "Fixture", Artist = "Test", Duration = 180,
                Position = position, Playing = playing };
        }

        private static void CheckClock()
        {
            var clock = new PlaybackClock();
            // Match the 80 ms UI timer and the first tick after the 650 ms poll delay.
            for (int ms = 0; ms <= 60000; ms += 80)
            {
                if (ms % 720 == 0) clock.Observe(Sample(10 + ms / 1000), ms);
                Check(Math.Abs(clock.Position(ms) - (10 + ms / 1000.0)) < 0.001,
                    "Whole-second updates must not replay lyrics");
            }
            clock.Observe(Sample(19.625), 61000);
            Check(clock.Position(61000) == 19.625, "Backward seek must preserve fractional seconds");
            clock.Observe(Sample(179), 62000);
            clock.Observe(Sample(0), 63000);
            Check(clock.Position(63500) == 0.5, "Repeating the same recording resets the clock");
            var updated = Sample(12.125);
            clock.Observe(updated, 64000);
            updated.Position = 12;
            clock.Observe(updated, 64720);
            Check(Math.Abs(clock.Position(64720) - 12.845) < 0.001,
                "Switching from fractional to integer time must not replay the current second");
            updated.Position = 22;
            clock.Observe(updated, 65000);
            Check(clock.Position(65000) == 22, "Apply a seek reported on the same playback object");
        }

        private static void CheckClockPhases()
        {
            // Include jitter and offsets within the first whole-second label.
            foreach (int interval in new[] { 720, 800, 880, 960, 1040, 0 })
            {
                for (int phase = 0; phase < 1000; phase += 50)
                {
                    var clock = new PlaybackClock();
                    var random = new Random(187 + phase);
                    int next = 0;
                    double previous = 0;
                    for (int ms = 0; ms <= 60000; ms += 80)
                    {
                        if (ms >= next)
                        {
                            clock.Observe(Sample(10 + (phase + ms) / 1000), ms);
                            next = ms + (interval == 0 ? 720 + 80 * random.Next(4) : interval);
                        }
                        double position = clock.Position(ms);
                        if (position < previous || Math.Abs(position - (10 + (phase + ms) / 1000.0)) >= 1)
                            throw new InvalidOperationException(string.Format(
                                "Clock drift or rewind at {0} ms (interval {1}, phase {2})", ms, interval, phase));
                        previous = position;
                    }
                }
            }
            Console.WriteLine("Playback clock: 120 one-minute scenarios passed.");
        }

        private static void CheckPause()
        {
            var fallback = new SessionFallback();
            for (int t = 0; t <= 30; t++)
            {
                var bar = Sample(Math.Min(28, 20 + t), t < 8);
                var observed = fallback.Resolve(Sample(10 + t), t * 1000, () => bar);
                if (t >= 8) Check(!observed.Playing && observed.Position == 28,
                    "A projected position crossing a confirmed pause must not resume playback");
            }
            var fresh = Sample(29);
            fresh.TimelineUpdated = DateTimeOffset.UtcNow;
            Check(fallback.Resolve(fresh, 31000, () => null) == fresh, "New timeline takes priority");
        }

        private static void CheckLateReads()
        {
            var reader = new BackgroundPlayback();
            var pending = new TaskCompletionSource<Playback>();
            int calls = 0;
            Func<Task<Playback>> start = () => { calls++; return pending.Task; };
            var song = Sample(11);
            Check(reader.PollBar(start, 0, 0) == null && reader.PollBar(start, 600, 0) == null &&
                calls == 1, "A pending UIA read must not spawn another");
            pending.SetResult(song);
            Check(reader.PollBar(start, 1200, 0) == song && calls == 1, "Use a fresh delayed UIA result");
            pending = new TaskCompletionSource<Playback>();
            Check(reader.PollBar(start, 2000, 0) == null && calls == 2, "Consume a delayed result only once");
            pending.SetResult(song);
            var next = Sample(17);
            Check(reader.PollBar(() => Task.FromResult(next), 7000, 0) == next, "Discard a stale UIA result");
        }

        private static void CheckBlockedSeek()
        {
            using (var request = new CancellationTokenSource())
            using (var started = new ManualResetEventSlim())
            {
                var blocked = new TaskCompletionSource<bool>();
                var first = Island.DeliverSeek(() => { started.Set(); return blocked.Task; }, request.Token);
                try
                {
                    Check(started.Wait(2000), "Seek worker did not start");
                    request.Cancel();
                    Check(first.Wait(2000) && !first.Result, "Blocked seek must return on cancellation");
                    var next = Island.DeliverSeek(() => Task.FromResult(true), CancellationToken.None);
                    Check(next.Wait(2000) && next.Result, "A subsequent seek may complete independently");
                    blocked.SetResult(true);
                    Check(!first.Result, "A late success must not revive the expired seek");
                }
                finally { blocked.TrySetResult(false); }
            }
        }
    }
}
