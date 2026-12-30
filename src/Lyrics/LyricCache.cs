using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    // Permanent automatic matches. User choices stay in settings.json.
    internal sealed class LyricCache
    {
        private readonly string directory;
        private readonly bool readOnly;
        private readonly object gate = new object();
        private const int MaxLength = 2 * 1024 * 1024;

        internal LyricCache(string directory, bool readOnly = false)
        {
            this.directory = directory;
            this.readOnly = readOnly;
        }

        private static string Digest(string value)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }

        private string Group(Playback song, string spotifyId, bool direct)
        {
            var identity = spotifyId == null ? song.Key : song.Key + "\nspotify:" + spotifyId;
            if (direct) identity += "\ndirect";
            return Path.Combine(directory, Digest(identity));
        }

        private sealed class Entry
        {
            public int Duration { get; set; }
            public string Album { get; set; }
            public Edition Match { get; set; }
            public bool WordsChecked { get; set; }
        }

        internal Edition Read(Playback song)
        {
            var result = ReadResult(song);
            return result == null ? null : result.Items[0];
        }

        internal CatalogResult ReadResult(Playback song)
        {
            lock (gate)
            {
                try
                {
                    if (Catalog.ValidSpotifyId(song.SpotifyId))
                    {
                        // A text-search fallback saved during an outage or exclusion must not erase a verified hit.
                        var exact = ReadGroup(song, song.SpotifyId, true) ?? ReadGroup(song, song.SpotifyId, false);
                        if (exact != null) return exact;
                    }
                    // Older entries remain useful offline until an ID-specific lookup succeeds.
                    return ReadGroup(song, null, false);
                }
                catch (Exception) { return null; } // Unreadable cache entries are replaced by the next successful lookup.
            }
        }

        private CatalogResult ReadGroup(Playback song, string spotifyId, bool direct)
        {
            // Look only in this song's directory. The sibling .json is the pre-library format.
            string group = Group(song, spotifyId, direct);
            var files = Directory.Exists(group) ? Directory.GetFiles(group, "*.json") : new string[0];
            var matches = files.Concat(new[] { group + ".json" })
                .Select(path => ReadFile(path, song, direct)).Where(e => e != null).ToList();
            if (matches.Count == 0) return null;
            if (string.IsNullOrWhiteSpace(song.Album) && matches.Select(e => e.Album ?? e.Match.Album)
                .Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) return null;
            var entry = matches.OrderBy(e => string.IsNullOrWhiteSpace(e.Album ?? e.Match.Album))
                .ThenBy(e => Math.Abs(e.Duration - song.Duration)).First();
            var result = new CatalogResult { CachedAlbum = entry.Album };
            result.Items.Add(entry.Match);
            if (entry.WordsChecked)
            {
                result.SpotifyLookupId = spotifyId;
                result.WordStatus = entry.Match.Decode().HasWords ? "已匹配" : "无逐字版本";
            }
            return result;
        }

        private Entry ReadFile(string path, Playback song, bool direct)
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > MaxLength) return null;
                var entry = new JavaScriptSerializer().Deserialize<Entry>(File.ReadAllText(path));
                if (entry == null || !Catalog.Allowed(song, entry.Match) || Math.Abs(entry.Duration - (long)song.Duration) > 2 ||
                    !song.CompatibleAlbum(entry.Album ?? entry.Match.Album)) return null;
                if (direct != (entry.Match.Source == Catalog.SpotifySource)) return null;
                // Recheck each saved release with its original player metadata. ReadGroup
                // rejects competing albums before returning a hit to an albumless bar.
                var evidence = string.IsNullOrWhiteSpace(song.Album) && !string.IsNullOrWhiteSpace(entry.Album)
                    ? song.WithAlbum(entry.Album) : song;
                if (!entry.Match.Instrumental && entry.Match.Decode().Count > 0 &&
                    (entry.Match.Source == Catalog.HubSource ? Catalog.HubMatches(entry.Match, song, song.Title, false) :
                     Catalog.Rank(new[] { entry.Match }, evidence, song.Title).Any())) return entry;
                if (!readOnly && entry.Match.Decode().Count == 0) file.Delete();
            }
            catch (Exception) { } // A damaged variant must not mask the other recordings.
            return null;
        }

        internal void Write(Playback song, Edition match, bool wordsChecked = false, bool onlyIfMissing = false)
        {
            if (readOnly || !Catalog.Allowed(song, match) || match.Instrumental || match.Decode().Count == 0) return;
            string id = Catalog.ValidSpotifyId(song.SpotifyId) ? song.SpotifyId : null;
            bool direct = match.Source == Catalog.SpotifySource;
            if (direct && id == null) return;
            lock (gate)
            {
                try
                {
                    if (onlyIfMissing && Read(song) != null) return;
                    var data = new JavaScriptSerializer().Serialize(new Entry { Duration = song.Duration, Album = song.Album,
                        Match = match, WordsChecked = wordsChecked });
                    if (Encoding.UTF8.GetByteCount(data) > MaxLength) return;
                    var folder = Directory.CreateDirectory(Group(song, id, direct));
                    var album = (song.Album ?? "").Trim().ToUpperInvariant();
                    string file = Path.Combine(folder.FullName, song.Duration + "-" + Digest(album).Substring(0, 24) + ".json");
                    string temp = file + ".tmp";
                    try
                    {
                        File.WriteAllText(temp, data);
                        if (File.Exists(file)) File.Replace(temp, file, null);
                        else File.Move(temp, file);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (InvalidOperationException) { }
            }
        }
    }
}
