using System;

namespace StillLyrics
{
    internal static class SpotifyIdRegression
    {
        private const string First = "6rqhFgbbKwnb9MLmUQDhG6";
        private const string Second = "6RqhFgbbKwnb9MLmUQDhG6";
        private const string Url = "https://open.spotify.com/track/";

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static Playback Sample(string id, double position)
        {
            return new Playback { SpotifyId = id, Artist = "Test", Title = "Same",
                Duration = 180, Playing = true, Position = position };
        }

        internal static void Run()
        {
            Check(SpotifyTrackId.Parse(" " + First + "\r\n") == First && SpotifyTrackId.Parse(Second) == Second,
                "Explicit Spotify IDs preserve case");
            Check(SpotifyTrackId.ParseLink(First) == null && SpotifyTrackId.ParseLink(null) == null,
                "UI Automation needs a typed link, never a bare string");
            foreach (string link in new[] { "spotify:track:" + First, Url + First, Url + First + "?si=abc#part",
                "https://open.spotify.com/intl-de/track/" + First + "/", "https://OPEN.SPOTIFY.COM/track/" + First })
                Check(SpotifyTrackId.Parse(link) == First && SpotifyTrackId.ParseLink(link) == First, "Valid Spotify track link");

            foreach (string invalid in new[] { null, "", " ", First.Substring(1), First + "A", First.Substring(1) + "Ａ",
                Url + First + "_", Url + First + "/extra", Url + First + "\n" + Second,
                "spotify:album:" + First, "spotify:track:" + First + ":1", "spotify:track:" + Url + First,
                "https://open.spotify.com/artist/" + First, "https://open.spotify.com/episode/" + First,
                "https://open.spotify.com.example.org/track/" + First, "https://open.spotify.com@sample.org/track/" + First,
                "https://sample.org/?next=" + Url + First, "Song " + Url + First })
                Check(SpotifyTrackId.Parse(invalid) == null, "Reject malformed, unrelated or non-track Spotify data");

            var a = Sample(First, 12);
            var b = Sample(Second, 12);
            var unknown = Sample(null, 12);
            Check(!a.SameRecording(b) && !b.SameRecording(a), "Distinct Spotify tracks must not share a recording");
            Check(a.SameRecording(unknown) && unknown.SameRecording(a), "Missing ID preserves metadata matching");
            unknown.Album = "Other";
            a.Album = "Studio";
            Check(!a.SameRecording(unknown), "Missing ID does not override an album conflict");

            var clock = new PlaybackClock();
            clock.Observe(a, 0);
            clock.Observe(b, 2000);
            Check(clock.Position(2000) == 12, "A Spotify ID change resets the playback clock");
        }
    }
}
