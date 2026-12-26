using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace StillLyrics
{
    // The listening worker serializes all calls. Only the current play changes on each checkpoint.
    internal sealed class ListeningStore
    {
        private readonly string directory, current, journal, imported;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        internal ListeningStore(string directory)
        {
            this.directory = directory;
            current = Path.Combine(directory, "current.tsv");
            journal = Path.Combine(directory, "plays.tsv");
            imported = Path.Combine(directory, "spotify.tsv");
        }

        internal void Save(ListenEntry entry)
        {
            var next = Encode(entry, false);
            Directory.CreateDirectory(directory);
            var previous = Read(current, false).Values.FirstOrDefault();
            if (previous != null && previous.Id != entry.Id)
            {
                // A crash between append and replace leaves two copies of the same ID.
                // Start on a new line even after an interrupted append.
                using (var file = new FileStream(journal, FileMode.Append, FileAccess.Write, FileShare.Read))
                {
                    var bytes = Utf8.GetBytes((file.Length == 0 ? "" : "\n") + Encode(previous, false));
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
            }
            Replace(current, new[] { next });
        }

        internal List<ListenEntry> ReadLocal()
        {
            var all = Read(journal, false);
            foreach (var item in Read(current, false)) all[item.Key] = item.Value;
            return all.Values.ToList();
        }

        internal List<ListenEntry> ReadImported()
        {
            return Read(imported, true).Values.ToList();
        }

        internal int Import(List<ListenEntry> entries)
        {
            var all = Read(imported, true);
            int original = all.Count;
            foreach (var item in entries)
            {
                if (!Valid(item, true)) throw new InvalidDataException("导入记录无效。");
                if (!all.ContainsKey(item.Id)) all.Add(item.Id, item);
            }
            if (all.Count == original) return 0;
            Directory.CreateDirectory(directory);
            Replace(imported, all.Values.Select(item => Encode(item, true)));
            return all.Count - original;
        }

        internal void Clear()
        {
            if (!Directory.Exists(directory)) return;
            foreach (var file in new[] { current, current + ".tmp", journal, imported, imported + ".tmp" })
                File.Delete(file);
        }

        private static void Replace(string path, IEnumerable<string> lines)
        {
            string temp = path + ".tmp";
            try
            {
                using (var output = new StreamWriter(temp, false, Utf8))
                {
                    foreach (string line in lines) output.WriteLine(line);
                    output.Flush();
                    ((FileStream)output.BaseStream).Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static bool Valid(ListenEntry item, bool spotify)
        {
            if (item == null || string.IsNullOrEmpty(item.Id) || item.EndUtc.Kind != DateTimeKind.Utc ||
                item.EndUtc.Ticks == 0 || item.Milliseconds <= 0 || string.IsNullOrWhiteSpace(item.Title) ||
                string.IsNullOrWhiteSpace(item.Artist)) return false;
            Guid id;
            if (!spotify) return Guid.TryParseExact(item.Id, "N", out id);
            return item.Id.Length == 34 && item.Id[0] == 'S' && (item.Id[1] == 'M' || item.Id[1] == 'E') &&
                Guid.TryParseExact(item.Id.Substring(2), "N", out id);
        }

        // Keep UTC ticks exactly. Encode free text so tabs and newlines cannot split a record.
        // The fixed-width ID at the end detects a torn last line.
        private static string Encode(ListenEntry item, bool spotify)
        {
            if (!Valid(item, spotify)) throw new InvalidDataException("听歌记录无效。");
            return string.Join("\t", item.EndUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                item.Milliseconds.ToString(CultureInfo.InvariantCulture),
                Convert.ToBase64String(Utf8.GetBytes(item.Title)), Convert.ToBase64String(Utf8.GetBytes(item.Artist)), item.Id);
        }

        private static ListenEntry Decode(string line)
        {
            string[] parts = line.Split('\t');
            long ticks, ms;
            if (parts.Length != 5 ||
                !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) ||
                !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out ms) ||
                ticks > DateTime.MaxValue.Ticks) return null;
            try
            {
                return new ListenEntry { Id = parts[4], EndUtc = new DateTime(ticks, DateTimeKind.Utc),
                    Milliseconds = ms, Title = Utf8.GetString(Convert.FromBase64String(parts[2])),
                    Artist = Utf8.GetString(Convert.FromBase64String(parts[3])) };
            }
            catch (FormatException) { return null; }
            catch (DecoderFallbackException) { return null; }
        }

        private static Dictionary<string, ListenEntry> Read(string path, bool spotify)
        {
            var all = new Dictionary<string, ListenEntry>(StringComparer.Ordinal);
            if (!File.Exists(path)) return all;
            foreach (string line in File.ReadLines(path))
            {
                if (line.Length == 0) continue;
                var item = Decode(line);
                if (Valid(item, spotify)) all[item.Id] = item;
                // Never rewrite a damaged import with a partial copy. The local append
                // log, by contrast, can retain all complete records around a torn line.
                else if (spotify) throw new InvalidDataException("Spotify 历史文件损坏，已保留原文件。");
            }
            return all;
        }
    }
}
