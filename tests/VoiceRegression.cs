using System;

namespace StillLyrics
{
    internal static class VoiceRegression
    {
        private static Lyrics Parse(string rows, string head = "")
        {
            return Lyrics.ParseTtml("<tt xmlns='http://www.w3.org/ns/ttml' " +
                "xmlns:m='http://www.w3.org/ns/ttml#metadata'>" + head + "<body><div>" + rows + "</div></body></tt>");
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            var duet = Parse("<p begin='2s' end='4s'>Lead<span m:role='x-bg'>" +
                "<span begin='1.5s' end='2.5s'>Ec</span><span begin='2.5s' end='4.25s'>ho</span>" +
                "<span m:role='x-translation' xml:lang='en'>Echo</span>" +
                "<span m:role='x-translation' xml:lang='zh'>回声</span></span></p>" +
                "<p begin='5s' end='6s'>Next</p>");
            var echo = duet.SecondVoice(2);
            Check(duet.Count == 2 && !duet.HasWords && !duet.HasTranslation && duet.At(2) == "Lead",
                "Background timings and translations must not upgrade the lead");
            Check(echo != null && echo.Text == "Echo" && echo.Translation == "回声" &&
                echo.At == 1.5 && echo.Until == 4.25 && echo.Highlight(2) == 2 && echo.Highlight(2.5) == 4,
                "Backing vocals have independent text, translation and word boundaries");
            Check(duet.SecondVoice(1.49) == null && duet.SecondVoice(1.5) == echo &&
                duet.SecondVoice(4.1) == echo && duet.SecondVoice(4.25) == null,
                "Unwrapped backing words may extend beyond either end of the lead");

            var linked = Parse("<p key='L1' begin='1s' end='5s'>Main" +
                "<span m:role='x-bg' begin='2s' end='3s'>Backing</span></p>",
                "<head><metadata><translation xml:lang='zh-Hans'><text for='L1'>主唱" +
                "<span m:role='x-bg'>伴唱</span></text></translation></metadata></head>");
            Line next;
            Check(linked.CurrentAndNext(2, out next).Translation == "主唱" &&
                linked.SecondVoice(2).Translation == "伴唱" && linked.SecondVoice(3) == null,
                "Linked subtitles must stay with their own singers");

            var overlap = Parse("<p begin='1s' end='6s'>A</p><p begin='2s' end='4s'>B</p>" +
                "<p m:role='x-bg' begin='2.5s' end='3s'>C</p>");
            var first = overlap.CurrentAndNext(1, out next);
            Check(overlap.Count == 2 && overlap.SecondVoice(1.9) == null && overlap.At(2) == "B" &&
                overlap.SecondVoice(2) == first && overlap.SecondVoice(2.5).Text == "C" &&
                overlap.SecondVoice(3) == first && overlap.At(4) == "A" && overlap.SecondVoice(4) == null &&
                overlap.At(6) == "", "Prefer explicit backing, then resume the ongoing phrase after a short overlap");
            var unison = Parse("<p begin='2s'>A</p><p begin='2s' end='4s'><span begin='2s'>B</span></p>" +
                "<p begin='4s'>C</p>");
            Check(unison.Count == 2 && unison.At(2) == "B" && unison.SecondVoice(2).Text == "A" &&
                unison.SecondVoice(4) == null, "Equal starts preserve the timed lead without leaking an open-ended second part");

            double start, end;
            Check(Rehearsal.TryRange(first, next, 250, 10, out start, out end) && start == .75 && end == 5.75,
                "The next singer does not cut off an explicitly timed phrase");
            var plain = Lyrics.Parse("[00:00.250]Start\n[00:10.500]Later");
            first = plain.CurrentAndNext(1, out next);
            Check(plain.SecondVoice(11) == null && Rehearsal.TryRange(first, next, 500, 12, out start, out end) &&
                start == 0 && end == 10, "LRC uses the next timestamp and clips to the start of the track");
            Check(Rehearsal.TryRange(next, null, -750, 12, out start, out end) && start == 11.25 && end == 12,
                "A delayed last line must still end at the track boundary");
            Check(!Rehearsal.TryRange(next, null, -2000, 12, out start, out end) &&
                !Rehearsal.TryRange(new Line { Text = "" }, null, 0, 12, out start, out end),
                "Never seek to an off-track or blank line");
            int offset;
            Check(Rehearsal.TryCalibrate(next, 10.25, out offset) && offset == 250 &&
                Rehearsal.TryCalibrate(next, 11, out offset) && offset == -500 &&
                Rehearsal.TryCalibrate(next, 50, out offset) && offset == -30000 &&
                !Rehearsal.TryCalibrate(next, double.NaN, out offset), "Calibrate absolute offsets in milliseconds");
        }
    }
}
