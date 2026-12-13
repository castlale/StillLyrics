using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    // Only automatic matches are evictable. User choices stay in settings.json.
    internal sealed class LyricCache
    {
        private readonly string directory;
        private readonly object gate = new object();
        private const int MaxLength = 2 * 1024 * 1024;

        internal LyricCache(string directory)
        {
            this.directory = directory;
        }

        private string FileName(Playback song)
        {
            using (var hash = SHA256.Create())
            {
                var key = hash.ComputeHash(Encoding.UTF8.GetBytes(song.Key));
                return Path.Combine(directory, BitConverter.ToString(key).Replace("-", "") + ".json");
            }
        }

        private sealed class Entry
        {
            public int Duration { get; set; }
            public Edition Match { get; set; }
        }

        internal Edition Read(Playback song)
        {
            lock (gate)
            {
                try
                {
                    var file = new FileInfo(FileName(song));
                    if (!file.Exists || file.Length > MaxLength || file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-30)) return null;
                    var entry = new JavaScriptSerializer().Deserialize<Entry>(File.ReadAllText(file.FullName));
                    if (entry == null || entry.Match == null || Math.Abs(entry.Duration - (long)song.Duration) > 2) return null;
                    if (!entry.Match.Instrumental && entry.Match.Decode().Count > 0 &&
                        Catalog.Rank(new[] { entry.Match }, song, song.Title).Any()) return entry.Match;
                    // Only remove this automatic entry. User-pinned versions live in settings.
                    file.Delete();
                    return null;
                }
                catch (Exception) { return null; } // Unreadable cache entries are replaced by the next successful lookup.
            }
        }

        internal void Write(Playback song, Edition match)
        {
            if (match == null || match.Instrumental || match.Decode().Count == 0) return;
            lock (gate)
            {
                try
                {
                    var data = new JavaScriptSerializer().Serialize(new Entry { Duration = song.Duration, Match = match });
                    if (Encoding.UTF8.GetByteCount(data) > MaxLength) return;
                    var folder = Directory.CreateDirectory(directory);
                    string file = FileName(song);
                    string temp = file + ".tmp";
                    try
                    {
                        File.WriteAllText(temp, data);
                        if (File.Exists(file)) File.Replace(temp, file, null);
                        else File.Move(temp, file);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                    var cutoff = DateTime.UtcNow.AddDays(-30);
                    foreach (var old in folder.GetFiles("*.json").Where(f => f.Name.Length == 69 &&
                        Path.GetFileNameWithoutExtension(f.Name).All(Uri.IsHexDigit))
                        .OrderByDescending(f => f.LastWriteTimeUtc).Where((f, i) => i >= 200 || f.LastWriteTimeUtc < cutoff))
                        old.Delete();
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (InvalidOperationException) { }
            }
        }
    }
}
