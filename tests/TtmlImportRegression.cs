using System;
using System.IO;
using System.Text;

namespace StillLyrics
{
    internal static class TtmlImportRegression
    {
        private const string Sample =
            "<tt xmlns='http://www.w3.org/ns/ttml' xmlns:ttm='http://www.w3.org/ns/ttml#metadata' xml:lang='en'>" +
            "<body><div><p begin='00:01.000' end='00:02.000'>" +
            "<span begin='00:01.000' end='00:01.500'>Hel</span><span begin='00:01.500' end='00:02.000'>lo</span>" +
            "<span ttm:role='x-translation' xml:lang='zh-CN'>你好</span></p></div></body></tt>";

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void CheckLyrics(Edition version, string stage)
        {
            Check(version != null && version.Ttml == Sample, stage + " must retain the TTML source");
            var lyrics = version.Decode();
            string next;
            var line = lyrics.Current(1.25, out next);
            Check(lyrics.HasWords && lyrics.HasTranslation && line != null && line.Text == "Hello" &&
                line.Translation == "你好" && line.Highlight(1.25) == 3 && line.Highlight(1.75) == 5,
                stage + " must retain word timing and translation");
        }

        private static void Reject(Playback song, string path, string content)
        {
            File.WriteAllText(path, content);
            try { Island.ReadLocalLyrics(song, path); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Invalid or oversized TTML was accepted");
        }

        internal static void Run()
        {
            var song = new Playback { Title = "Fixture", Artist = "Singer", LeadArtist = "Singer", Duration = 120 };
            string folder = Path.Combine(Path.GetTempPath(), "StillLyrics-Ttml-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "local.TtMl");
                File.WriteAllText(path, Sample, Encoding.UTF8);
                var version = Island.ReadLocalLyrics(song, path);
                Check(version.Source == "本地" && version.Id == Path.GetFileName(path) && version.Title == song.Title &&
                    version.Artist == song.Artist && version.Duration == song.Duration, "Bind TTML to the selected recording");
                CheckLyrics(version, "Local import");
                File.Delete(path);

                string settings = Path.Combine(folder, "settings.json");
                var library = new Library();
                library.Choice(song, true).Pinned = version;
                library.Save(settings);
                var choice = Library.Load(settings).Choice(song, false);
                CheckLyrics(choice == null ? null : choice.Pinned, "Pinned version after restart");

                new LyricCache(folder).Write(song, version);
                CheckLyrics(new LyricCache(folder).Read(song), "Disk cache");

                path = Path.Combine(folder, "invalid.ttml");
                Reject(song, path, "<tt><body>");
                Reject(song, path, "[00:01]Not XML");
                Reject(song, path, Sample.PadRight(1024 * 1024 + 1));

                string lrc = Path.Combine(folder, "local.LRC"), yrc = Path.Combine(folder, "local.YrC");
                File.WriteAllText(lrc, "[00:01]Line");
                File.WriteAllText(yrc, "[1000,500](1000,500,0)Word");
                Check(Island.ReadLocalLyrics(song, lrc).Decode().At(1) == "Line", "Local LRC import");
                var words = Island.ReadLocalLyrics(song, yrc).Decode();
                Check(words.HasWords && words.At(1) == "Word", "Local YRC import");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
