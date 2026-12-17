using System;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace StillLyrics
{
    internal static class TtmlRegression
    {
        private const string Root = "<tt xmlns='http://www.w3.org/ns/ttml' xmlns:m='http://www.w3.org/ns/ttml#metadata' " +
            "xmlns:s='http://www.w3.org/ns/ttml#styling' xmlns:i='http://music.apple.com/lyric-ttml-internal'";

        private static Lyrics Parse(string content, string head = "", string attributes = "", string translated = null)
        {
            return Lyrics.ParseTtml(Root + attributes + ">" + head + "<body><div begin='1s'>" +
                content + "</div></body></tt>", translated);
        }

        private static void Check(bool passed, string reason)
        {
            if (!passed) throw new InvalidOperationException(reason);
        }

        internal static void Run()
        {
            var culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                var times = Parse("<p begin='1:02.34' end='1:04'>C</p><p begin='1.2' end='1.8'>A</p>" +
                    "<p begin='2000ms' end='2.25s'>B</p><p begin='00:01:35.000' end='96'>D</p>" +
                    "<p begin='01:75.000'>Bad</p><p begin='-1'>Bad</p><p begin='1.0' end='0.5'>Bad</p>" +
                    "<p begin='NaN'>Bad</p><p begin='99999999999999999999999999s'>Bad</p>");
                Check(times.Count == 4 && times.At(1.199) == "" && times.At(1.2) == "A" && times.At(2) == "B" &&
                    times.At(2.25) == "" && times.At(62.34) == "C" && times.At(95) == "D" && times.At(96) == "",
                    "Absolute TTML clock, seconds, milliseconds, end times and culture independence");
            }
            finally { Thread.CurrentThread.CurrentCulture = culture; }

            string next;
            var lyrics = Parse("<p begin='4.240' end='5.800' m:agent='v2000'>\n" +
                "<span m:role='x-bg'><span begin='4.2'>Noise</span><span m:role='x-translation'>Other</span></span>" +
                "<span begin='4.240'>A&amp;B</span> <span begin='4.536'>中</span>\n  " +
                "<span begin='4.852'>文</span><span begin='0' end='0'> </span><span begin='5.158'>🎵</span>" +
                "<span m:role='x-roman'>roman</span><span m:role='x-translation' xml:lang='en'>English</span>" +
                "<span m:role='x-translation' xml:lang='zh-Hans'>译文</span></p>" +
                "<p begin='5.900' end='6.5'>Next</p>", translated: "[00:04.240]External");
            var line = lyrics.Current(4.240, out next);
            Check(line.Text == "A&B 中文 🎵" && line.Translation == "译文" && next == "Next" &&
                line.Words.Count == 4 && line.Highlight(4.24) == 3 && line.Highlight(4.535) == 3 &&
                line.Highlight(4.536) == 5 && line.Highlight(4.852) == 6 && line.Highlight(5.158) == line.Text.Length,
                "Keep significant spaces and UTF-16 boundaries, exclude backing vocals, prefer inline Chinese");
            Check(lyrics.At(5.85) == line.Text && lyrics.At(5.9) == "Next", "Avoid a brief rest icon between phrases");
            var zero = Parse("<p begin='1' end='3'><span begin='1' end='3'>Go</span>" +
                "<span begin='3' end='3'>!</span></p>");
            line = zero.Current(2, out next);
            Check(line.Words.Count == 1 && line.Highlight(2) == 3 && zero.At(3) == "",
                "Zero-duration punctuation belongs to the last sung word");
            lyrics = Parse("<p i:key='L2' begin='00:02'><span begin='2.2'>Go </span><span begin='2.5'>now</span></p>" +
                "<p i:key='L3' begin='4'>Again</p>", "<head><metadata><iTunesMetadata><translations>" +
                "<translation xml:lang='zh-Hans' type='subtitle'><text for='L2'><span>现在</span>出发" +
                "<span m:role='x-bg'>Noise</span></text></translation></translations>" +
                "<transliterations><transliteration><text for='L3'>Roman</text></transliteration></transliterations>" +
                "</iTunesMetadata></metadata></head>", translated: "[00:04.01]再来");
            line = lyrics.Current(2, out next);
            Check(line.Text == "Go now" && line.Highlight(2.1) == 0 && line.Translation == "现在出发" &&
                lyrics.Current(4, out next).Translation == "再来", "Apple linked subtitles and external fallback");

            var ruby = Parse("<p begin='29.573' end='31'><span s:ruby='container'><span s:ruby='base'>音</span>" +
                "<span s:ruby='textContainer'><span s:ruby='text' begin='29.573' end='29.8'>お</span>" +
                "<span s:ruby='text' begin='29.8' end='30'>と</span></span></span><span begin='30'>楽</span></p>");
            line = ruby.Current(29.6, out next);
            Check(line.Text == "音楽" && line.Words.Count == 2 && line.Highlight(29.6) == 1 && line.Highlight(30) == 2,
                "Use ruby timing on base text without appending pronunciation");
            var plain = Parse("<p begin='10'><span begin='10'>Plain</span></p>", attributes: " i:timing='Line'");
            Check(plain.Count == 1 && !plain.HasWords && plain.At(10) == "Plain", "Explicit line-only timing");
            var overlap = Parse("<p begin='1' end='4'>A</p><p begin='2' end='3'>B</p>" +
                "<p begin='2' end='3'>C</p><p><span begin='5.1s' end='6s'>D</span></p>");
            Check(overlap.Count == 3 && overlap.At(1) == "A" && overlap.At(2) == "B" && overlap.At(5.1) == "D",
                "Stable lead on overlapping singers and a missing paragraph start");
            foreach (string invalid in new[] { null, "", "<tt>", "<html><body><p begin='1'>X</p></body></html>",
                "<!DOCTYPE tt [<!ENTITY f 'not allowed'>]><tt><body><p begin='1'>&f;</p></body></tt>",
                "<tt><body>" + string.Concat(Enumerable.Repeat("<div>", 40)) + "<p begin='1'>X</p>" +
                    string.Concat(Enumerable.Repeat("</div>", 40)) + "</body></tt>", new string('X', 1024 * 1024 + 1) })
                Check(Lyrics.ParseTtml(invalid).Count == 0, "Invalid TTML should not become a pinned lyric");
        }
    }
}
