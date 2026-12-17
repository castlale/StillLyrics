using System;
using System.Text.RegularExpressions;

namespace StillLyrics
{
    internal static class SpotifyTrackId
    {
        private const string TrackUri = "spotify:track:";
        private const string Id = "[A-Za-z0-9]{22}";
        private static readonly Regex Bare = new Regex(@"\A" + Id + @"\z");
        private static readonly Regex Link = new Regex(
            @"\A(?i:https://open\.spotify\.com)/(?:intl-[A-Za-z]{2}(?:-[A-Za-z]{2})?/)?track/(" +
            Id + @")/?(?:[?#][^\s\p{Cc}]*)?\z", RegexOptions.CultureInvariant);

        // A bare Spotify ID does not specify a resource type. Only an explicit user search may supply one.
        internal static string Parse(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string value = input.Trim();
            return Bare.IsMatch(value) ? value : ParseLink(value);
        }

        internal static string ParseLink(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string value = input.Trim();
            if (value.StartsWith(TrackUri, StringComparison.OrdinalIgnoreCase))
            {
                string id = value.Substring(TrackUri.Length);
                return Bare.IsMatch(id) ? id : null;
            }
            var match = Link.Match(value);
            return match.Success ? match.Groups[1].Value : null;
        }
    }
}
