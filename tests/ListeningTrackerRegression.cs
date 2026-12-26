using System;
using System.Collections.Generic;

namespace StillLyrics
{
    internal static class ListeningTrackerRegression
    {
        private static readonly DateTime Start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static Playback Song(double position, bool playing = true)
        {
            return new Playback { Title = "Test song", Artist = "Lead、Guest", LeadArtist = "Lead",
                Duration = 180, Position = position, Playing = playing };
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Listening tracker: " + message);
        }

        internal static void Run()
        {
            var rows = new List<ListenEntry>();
            var t = new ListeningTracker(rows.Add);
            for (int ms = 0; ms <= 36000; ms += 720)
                t.Observe(Song(ms / 1000), ms, Start.AddMilliseconds(ms));
            Check(rows.Count == 2 && rows[0].Milliseconds >= 15000 && rows[0].Milliseconds < 17000 &&
                rows[1].Milliseconds >= 30000 && rows[1].Milliseconds < 34000, "immutable checkpoints");
            t.Observe(Song(36.25, false), 36720, Start.AddMilliseconds(36720));
            t.Observe(Song(36.25, false), 38000, Start.AddMilliseconds(38000));
            Check(rows.Count == 3 && rows[2].Milliseconds == 36250 && rows[0].Id == rows[2].Id &&
                rows[2].Artist == "Lead", "whole-second clock and pause tail");
            t.Observe(Song(36.25), 50000, Start.AddMilliseconds(50000));
            t.Observe(Song(37.25), 51000, Start.AddMilliseconds(51000));
            t.Observe(Song(125), 52000, Start.AddMilliseconds(52000));
            t.Observe(Song(126), 53000, Start.AddMilliseconds(53000));
            t.Observe(Song(10), 54000, Start.AddMilliseconds(54000));
            t.Observe(Song(11), 55000, Start.AddMilliseconds(55000));
            t.Stop();
            t.Stop();
            Check(rows.Count == 4 && rows[3].Id == rows[0].Id && rows[3].Milliseconds == 39250,
                "pause, seeks and multiple stops must not create plays or count skipped audio");

            rows.Clear();
            var item = Song(178.5);
            item.TimelineUpdated = Start;
            t.Observe(item, 0, Start);
            item.Position = 179.5;
            t.Observe(item, 1000, Start.AddSeconds(1));
            item.Position = 0.5;
            t.Observe(item, 2000, Start.AddSeconds(2));
            item.Position = 1.5;
            t.Observe(item, 3000, Start.AddSeconds(3));
            item.Title = "Next";
            item.LeadArtist = null;
            item.Position = 0;
            t.Observe(item, 4000, Start.AddSeconds(4));
            item.Position = 0.7;
            t.Observe(item, 4700, Start.AddSeconds(4.7));
            t.Observe(null, 5000, Start.AddSeconds(5));
            Check(rows.Count == 3 && rows[0].Id != rows[1].Id && rows[1].Id != rows[2].Id &&
                rows[0].Milliseconds == 1500 && rows[0].EndUtc == Start.AddMilliseconds(1500) &&
                rows[1].Milliseconds == 1500 && rows[1].Title == "Test song" &&
                rows[2].Title == "Next" && rows[2].Artist == "Lead、Guest" && rows[2].Milliseconds == 700,
                "repeat boundary, reused session object, track change and loss of playback");

            rows.Clear();
            t.Observe(Song(1), 0, Start);
            t.Observe(Song(2), 1000, Start.AddSeconds(5));
            t.Observe(Song(100), 99000, Start.AddSeconds(99));
            for (int i = 100; i < 120; i++) t.Observe(Song(100), i * 1000, Start.AddSeconds(i));
            t.Observe(Song(101), 120000, Start.AddSeconds(120));
            t.Observe(Song(102), 121000, Start.AddSeconds(121));
            t.Observe(Song(179), 122000, Start.AddSeconds(122));
            t.Observe(Song(180), 123000, Start.AddSeconds(123));
            t.Observe(Song(180), 124000, Start.AddSeconds(124));
            t.Observe(Song(double.NaN), 125000, Start.AddSeconds(125));
            Check(rows.Count == 1 && rows[0].Milliseconds == 3000 && rows[0].EndUtc == Start.AddSeconds(123),
                "monotonic accounting ignores wall clock drift, suspend, stalls and frozen end");
            var malformed = Song(1);
            malformed.Title = new string('q', 513);
            t.Observe(malformed, 126000, Start);
            malformed.Position = 2;
            t.Observe(malformed, 127000, Start);
            t.Observe(Song(0, false), 128000, Start);
            t.Observe(Song(5, false), 129000, Start);
            t.Stop();
            Check(rows.Count == 1, "no zero-length, paused-only or invalid entries");

            rows.Clear();
            t.Observe(Song(179.35), 0, Start);
            for (int ms = 650; ms <= 6500; ms += 650)
                t.Observe(Song(180), ms, Start.AddMilliseconds(ms));
            t.Observe(Song(0), 7150, Start.AddMilliseconds(7150));
            t.Observe(Song(0.65), 7800, Start.AddMilliseconds(7800));
            t.Stop();
            Check(rows.Count == 2 && rows[0].Id != rows[1].Id && rows[0].Milliseconds == 650 &&
                rows[0].EndUtc == Start.AddMilliseconds(650) && rows[1].Milliseconds == 650,
                "a delayed restart at the frozen end splits plays without charging the gap");

            rows.Clear();
            item = Song(0);
            item.TimelineUpdated = Start;
            for (int ms = 0; ms <= 13000; ms += 650)
            {
                item.Position = ms / 1000.0;
                t.Observe(item, ms, Start.AddMilliseconds(ms));
            }
            t.Observe(Song(13, false), 13650, Start.AddMilliseconds(13650));
            t.Observe(Song(13), 14300, Start.AddMilliseconds(14300));
            t.Observe(Song(75), 76300, Start.AddMilliseconds(76300));
            t.Observe(Song(75.65), 76950, Start.AddMilliseconds(76950));
            t.Stop();
            Check(rows.Count == 2 && rows[0].Id == rows[1].Id && rows[0].Milliseconds == 13000 &&
                rows[1].Milliseconds == 13650, "an unchanged Windows timeline stamp can advance, a sampling gap cannot");
            Console.WriteLine("Listening tracker regression passed.");
        }
    }
}
