using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace StillLyrics
{
    internal sealed class Word
    {
        public double Start;
        internal double? End;
        public int EndIndex;
    }

    internal sealed class Line
    {
        public double At;
        public double Until = double.PositiveInfinity;
        public string Text, Translation;
        public List<Word> Words = new List<Word>();
        public int Highlight(double time)
        {
            int count = 0;
            foreach (var word in Words)
            {
                if (word.Start > time)
                    break;
                count = word.EndIndex;
            }

            return count;
        }
    }

    internal sealed partial class Lyrics
    {
        private static readonly char[] LineBreaks = { '\r', '\n' };
        private static readonly Regex Stamp = new Regex(@"\[([0-9]{1,3}):([0-5][0-9])(?:[.:]([0-9]{1,3}))?\]", RegexOptions.Compiled);
        private static readonly Regex WordStamp = new Regex(@"<([0-9]{1,3}):([0-5][0-9])(?:[.:]([0-9]{1,3}))?>", RegexOptions.Compiled);
        private static readonly Regex YrcLine = new Regex(@"^\[([0-9]+),[0-9]+\]", RegexOptions.Compiled);
        private static readonly Regex YrcWord = new Regex(@"\(([0-9]+),[0-9]+,[0-9]+\)", RegexOptions.Compiled);
        private static readonly Regex VisibleText = new Regex(@"[^\s\p{Cf}\p{Cc}\uFFFD]");
        private static readonly Regex InstrumentalNotice = new Regex(
            @"^\s*(?:纯音乐|純音樂)\s*[,，]?\s*(?:请欣赏|請欣賞)\s*[。.!！]?\s*$");
        private readonly List<Line> lines = new List<Line>();
        private Line[] backing, overlapping;
        public int Count
        {
            get
            {
                return lines.Count;
            }
        }

        public bool HasWords { get; private set; }
        public bool HasTranslation { get; private set; }

        internal double FirstVocal { get; private set; }
        internal double LastVocal { get; private set; }

        internal static string ReadFile(string path)
        {
            const string error = "无法正确读取歌词编码，请将文件另存为 UTF-8 后重试。";
            try
            {
                var text = DecodeFile(File.ReadAllBytes(path));
                if (text.IndexOf('\0') >= 0 || text.IndexOf('\uFFFD') >= 0)
                    throw new InvalidDataException(error);
                return text;
            }
            catch (DecoderFallbackException ex) { throw new InvalidDataException(error, ex); }
        }

        private static string DecodeFile(byte[] bytes)
        {
            var utf8 = new UTF8Encoding(true, true);
            // A BOM is authoritative. Check UTF-32 before its overlapping UTF-16 prefix.
            foreach (var encoding in new Encoding[] { new UTF32Encoding(false, true, true),
                new UTF32Encoding(true, true, true), new UnicodeEncoding(false, true, true),
                new UnicodeEncoding(true, true, true), utf8 })
            {
                var prefix = encoding.GetPreamble();
                if (bytes.Take(prefix.Length).SequenceEqual(prefix))
                    return encoding.GetString(bytes, prefix.Length, bytes.Length - prefix.Length);
            }
            try { return utf8.GetString(bytes); }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes);
            }
        }

        private static double Time(Match m)
        {
            return int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value) + int.Parse(m.Groups[3].Value.PadRight(3, '0')) / 1000.0;
        }

        internal static Lyrics Parse(string raw)
        {
            return Parse(raw, null, null);
        }

        internal static Lyrics Parse(string raw, string translated, string yrc, bool catalog = false)
        {
            var result = new Lyrics();
            var ordered = new SortedDictionary<double, Line>();
            raw = raw ?? "";
            var offset = Regex.Match(raw, @"\[offset:\s*([+-]?[0-9]+)\s*\]", RegexOptions.IgnoreCase);
            int ms = 0;
            if (offset.Success)
                int.TryParse(offset.Groups[1].Value, out ms);
            foreach (string row in raw.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries))
            {
                var stamps = Stamp.Matches(row);
                if (stamps.Count == 0)
                    continue;
                string body = Stamp.Replace(row, "").Trim();
                var markers = WordStamp.Matches(body);
                string text = WordStamp.Replace(body, "");
                if (!VisibleText.IsMatch(text)) text = "";
                foreach (Match stamp in stamps)
                {
                    double at = Time(stamp) - ms / 1000.0;
                    var line = new Line
                    {
                        At = at,
                        Text = text
                    };
                    int prefix = markers.Count == 0 ? 0 : markers[0].Index;
                    for (int i = 0; text.Length > 0 && i < markers.Count; i++)
                    {
                        var mark = markers[i];
                        int next = i + 1 < markers.Count ? markers[i + 1].Index : body.Length;
                        int length = next - mark.Index - mark.Length;
                        prefix += length;
                        if (length > 0)
                            line.Words.Add(new Word { Start = Time(mark) - ms / 1000.0 + Time(stamp) - Time(stamps[0]), EndIndex = prefix });
                    }

                    Line prior;
                    if (ordered.TryGetValue(at, out prior) && prior.Text.Length > 0)
                    {
                        if (line.Text != prior.Text && line.Text.Length > 0)
                            prior.Translation = line.Text;
                    }
                    else
                        ordered[at] = line;
                }
            }

            if (!string.IsNullOrWhiteSpace(yrc))
            {
                // A timed catalog notice must not prevent a real YRC from standing on its own.
                bool hasLrc = HasText(ordered.Values, catalog);
                if (!hasLrc) ordered.Clear();
                var paired = new HashSet<Line>();
                foreach (string row in yrc.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries))
                {
                    var start = YrcLine.Match(row);
                    int lineMs;
                    if (!start.Success || !int.TryParse(start.Groups[1].Value, out lineMs))
                        continue;
                    var line = new Line { At = lineMs / 1000.0 };
                    var body = new StringBuilder();
                    var words = YrcWord.Matches(row);
                    for (int i = 0; i < words.Count; i++)
                    {
                        int wordMs;
                        var word = words[i];
                        if (!int.TryParse(word.Groups[1].Value, out wordMs)) continue;
                        // Only a complete timing tuple ends a word. Parentheses can be lyrics.
                        int from = word.Index + word.Length;
                        int to = i + 1 < words.Count ? words[i + 1].Index : row.Length;
                        body.Append(row, from, to - from);
                        double startAt = wordMs / 1000.0;
                        // Some YRC tracks encode untimed spaces with (0,0,0).
                        if (startAt >= line.At && (line.Words.Count == 0 || startAt >= line.Words[line.Words.Count - 1].Start))
                            line.Words.Add(new Word { Start = startAt, EndIndex = body.Length });
                    }

                    line.Text = body.ToString();
                    if (line.Text.Length == 0) continue;
                    if (!VisibleText.IsMatch(line.Text))
                    {
                        if (!hasLrc && !ordered.ContainsKey(line.At))
                            ordered[line.At] = new Line { At = line.At, Text = "" };
                        continue;
                    }
                    if (!hasLrc)
                    {
                        ordered[line.At] = line;
                        continue;
                    }
                    // Pair only with an unused LRC row, never another occurrence in the YRC track.
                    var key = Compact(line.Text);
                    var prior = ordered.Values.Where(x => Math.Abs(x.At - line.At) < 1.5 && !paired.Contains(x) &&
                        x.Text.Length > 0 && Compact(x.Text) == key).OrderBy(x => Math.Abs(x.At - line.At)).FirstOrDefault();
                    if (prior != null)
                    {
                        paired.Add(prior);
                        prior.Text = line.Text;
                        prior.Words = line.Words;
                    }
                }
            }

            // A blank line can mark a deliberate break. Reject only an entirely empty track.
            if (!HasText(ordered.Values, catalog)) return result;
            result.lines.AddRange(ordered.Values);
            return result.Finish(translated);
        }

        private static bool HasText(IEnumerable<Line> source, bool catalog)
        {
            return source.Any(line => line.Text.Length > 0 && (!catalog || !InstrumentalNotice.IsMatch(line.Text)));
        }

        private Lyrics Finish(string translated, bool preferEmbedded = false)
        {
            if (!string.IsNullOrWhiteSpace(translated))
                foreach (var line in Parse(translated).lines)
                {
                    var original = lines.Where(x => Math.Abs(x.At - line.At) < 0.25).OrderBy(x => Math.Abs(x.At - line.At)).FirstOrDefault();
                    if (original != null && original.Text != line.Text && line.Text.Length > 0 &&
                        (!preferEmbedded || string.IsNullOrWhiteSpace(original.Translation)))
                        original.Translation = line.Text;
                }

            var first = lines.FirstOrDefault(l => l.Text.Length != 0);
            var last = lines.LastOrDefault(l => l.Text.Length != 0);
            FirstVocal = first == null ? 0 : first.At;
            LastVocal = last == null ? 0 : double.IsInfinity(last.Until) ? last.At : last.Until;
            HasWords = lines.Any(x => x.Words.Count > 0);
            HasTranslation = lines.Any(x => !string.IsNullOrWhiteSpace(x.Translation));
            return this;
        }

        private static string Compact(string s)
        {
            return Regex.Replace(s, @"[\s\p{P}]", "");
        }

        public Line Current(double time, out string next)
        {
            Line following;
            var current = CurrentAndNext(time, out following);
            next = following == null ? "" : following.Text;
            return current;
        }

        private int NextIndex(double time)
        {
            int lo = 0, hi = lines.Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (lines[mid].At <= time)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo;
        }

        internal Line CurrentAndNext(double time, out Line next)
        {
            int index = NextIndex(time);
            next = index < lines.Count ? lines[index] : null;
            if (index == 0) return null;
            var lead = lines[index - 1];
            if (time < lead.Until) return lead;
            // Resume a longer phrase when an overlapping, shorter one has finished.
            var continuing = ActiveVoice(overlapping, time, null);
            if (continuing != null) return continuing;
            // Bridge short gaps on screen without extending the actual replay interval.
            return next != null && next.At - lead.Until < .35 ? lead : null;
        }

        // Blank stamps mark pauses. They stay on the timeline but take no space in the surrounding text.
        internal Line AdjacentVocal(Line anchor, int direction)
        {
            if (anchor == null) return null;
            int index = NextIndex(anchor.At) - 1;
            if (index < 0 || lines[index] != anchor) return null;
            int step = direction > 0 ? 1 : -1;
            for (int i = index + step; i >= 0 && i < lines.Count; i += step)
                if (!string.IsNullOrWhiteSpace(lines[i].Text)) return lines[i];
            return null;
        }

        private static Line ActiveVoice(Line[] voices, double time, Line except)
        {
            if (voices == null) return null;
            foreach (var voice in voices)
                if (voice != except && voice.At <= time && time < voice.Until)
                    return voice;
            return null;
        }

        internal Line SecondVoice(double time)
        {
            var background = ActiveVoice(backing, time, null);
            if (background != null || overlapping == null) return background;
            Line next;
            return ActiveVoice(overlapping, time, CurrentAndNext(time, out next));
        }

        public string At(double time)
        {
            string next;
            var line = Current(time, out next);
            return line == null ? "" : line.Text;
        }
    }
}
