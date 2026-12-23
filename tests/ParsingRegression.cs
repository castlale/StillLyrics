using System;
using System.IO;
using System.Text;

namespace StillLyrics
{
    internal static class ParsingRegression
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            const string notice = "[00:05.00]纯音乐，请欣赏\n";
            Check(new Edition { Source = "网易云", Lrc = notice }.Decode().Count == 0 &&
                new Edition { Source = "网易云", Lrc = "[00:00]\n[00:03]純音樂, 請欣賞。" }.Decode().Count == 0,
                "A timed instrumental notice is not a synced lyric");
            Check(new Edition { Source = "网易云", Lrc = notice, WordTiming = "[1000,500](1000,500,0)Song" }
                .Decode().At(2) == "Song", "A placeholder LRC must not hide valid timed words");
            Check(new Edition { Source = "本地", Lrc = notice }.Decode().Count == 1 &&
                new Edition { Source = "网易云", Lrc = notice + "[00:07]Second" }.Decode().Count == 2,
                "Preserve user imports and real verses containing the same phrase");
            const string repeated = "[1000,500](1000,500,0)OH\r[1500,500](1500,500,0)OH\r[2000,500](2000,500,0)OH";
            foreach (var lrc in new[] { null, "[00:01]OH\n[00:01.5]OH\n[00:02]OH" })
            {
                var track = Lyrics.Parse(lrc, null, repeated);
                Check(track.Count == 3, "Keep every occurrence of repeated YRC lines");
                for (int i = 0; i < 3; i++)
                {
                    double start = 1 + i * .5;
                    Line next;
                    var line = track.CurrentAndNext(start + .1, out next);
                    Check(line != null && line.At == start && line.Words.Count == 1 &&
                        line.Words[0].Start == start && line.Highlight(start + .1) == 2, "Repeated word timing");
                }
            }
            string following;
            var single = Lyrics.Parse("[00:01]OH", null, repeated);
            Check(single.Count == 1 && single.Current(1.1, out following).Highlight(1.1) == 2, "Pair an LRC row only once");
            var echoes = Lyrics.Parse(null, null, "[1000,900](1000,500,0)Hey (echo)(1500,400,0)!\n" +
                "[2000,500](2000,500,0)(echo)\n[3000,500](0,0,0) \n[3500,500](3500,500,0)End");
            var first = echoes.Current(1.1, out following);
            Check(first.Text == "Hey (echo)!" && following == "(echo)" && first.Highlight(1.1) == 10 &&
                first.Highlight(1.5) == 11 && echoes.At(3.1) == "", "Only timing tuples delimit YRC words");

            var mixed = Lyrics.Parse("[00:0１]bad\r[00:02]\u200b\r[00:02]Good\r\n[00:03]\r[00:04]End",
                "[00:0１]bad\n[00:02]译文", null);
            Check(mixed.Count == 3 && mixed.At(2) == "Good" && mixed.Current(2, out following).Translation == "译文" &&
                mixed.At(3) == "" && mixed.At(4) == "End", "Recover good rows after invalid stamps and invisible duplicates");
            Check(Lyrics.Parse("[00:0１]bad").Count == 0 && Lyrics.Parse("[00:01]\uFFFD\uFFFD").Count == 0,
                "Bad pinned lyrics must not block fallback");
            var badYrc = Lyrics.Parse(null, null, "[99999999999999,10](0,0,0)bad\n[1000,20](99999999999999,20,0)bad\n" +
                "[2000,20](2000,20,0)Good");
            Check(badYrc.Count == 1 && badYrc.At(2) == "Good", "Skip invalid YRC timestamps without losing later lines");
            CheckFiles();
        }

        private static void CheckFiles()
        {
            const string lyrics = "[00:01]你好";
            string file = Path.GetTempFileName();
            try
            {
                foreach (var encoding in new[] { Encoding.GetEncoding(936), new UTF8Encoding(false), Encoding.UTF8,
                    Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.UTF32, new UTF32Encoding(true, true) })
                {
                    File.WriteAllText(file, lyrics, encoding);
                    Check(Lyrics.ReadFile(file) == lyrics, "Import " + encoding.WebName);
                }
                foreach (var bytes in new[] { new byte[] { 0x81 }, new byte[] { 0xef, 0xbb, 0xbf, 0xc4, 0xe3 },
                    new byte[] { 0xff, 0xfe, 0x30 }, Encoding.UTF8.GetBytes("[00:01]\uFFFD"), new byte[] { 0 } })
                {
                    File.WriteAllBytes(file, bytes);
                    try { Lyrics.ReadFile(file); }
                    catch (InvalidDataException) { continue; }
                    throw new InvalidOperationException("Invalid local lyrics must not be pinned");
                }
            }
            finally { File.Delete(file); }
        }
    }
}
