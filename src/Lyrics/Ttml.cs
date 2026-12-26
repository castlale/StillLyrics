using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace StillLyrics
{
    internal sealed partial class Lyrics
    {
        // AMLL uses absolute song times, including inside a timed div or p.
        private static readonly Regex TtmlClock = new Regex(
            @"\A(?:([0-9]{1,2}):)?([0-5]?[0-9]):([0-5][0-9](?:\.[0-9]{1,6})?)\z");
        private static readonly Regex TtmlSeconds = new Regex(@"\A([0-9]{1,9}(?:\.[0-9]{1,6})?)(ms|s)?\z");

        private static double? TtmlTime(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            value = value.Trim();
            var clock = TtmlClock.Match(value);
            if (clock.Success)
            {
                var hours = clock.Groups[1].Success ? int.Parse(clock.Groups[1].Value) : 0;
                return hours * 3600 + int.Parse(clock.Groups[2].Value) * 60 +
                    double.Parse(clock.Groups[3].Value, CultureInfo.InvariantCulture);
            }
            var seconds = TtmlSeconds.Match(value);
            if (!seconds.Success) return null;
            double number = double.Parse(seconds.Groups[1].Value, CultureInfo.InvariantCulture);
            return seconds.Groups[2].Value == "ms" ? number / 1000 : number;
        }

        private static string Attribute(XElement element, string localName)
        {
            return (string)element.Attributes().FirstOrDefault(a => a.Name.LocalName == localName && !a.IsNamespaceDeclaration);
        }

        private static bool Auxiliary(XElement element)
        {
            string role = Attribute(element, "role");
            return role == "x-bg" || role == "x-roman" || role == "x-translation" || role == "x-transliteration";
        }

        // Text between adjacent spans can be a real word separator. Ignore XML indentation only.
        private static void AppendTtml(XElement element, StringBuilder text, Line line)
        {
            foreach (var node in element.Nodes())
            {
                var literal = node as XText;
                if (literal != null)
                {
                    string part = literal.Value;
                    if (part.IndexOfAny(LineBreaks) >= 0)
                        part = string.Join(" ", part.Split(LineBreaks).Select(x => x.Trim()).Where(x => x.Length > 0));
                    if (text.Length == 0) part = part.TrimStart();
                    text.Append(part);
                    continue;
                }
                var child = node as XElement;
                if (child == null || Auxiliary(child)) continue;
                if (child.Name.LocalName == "br") { if (text.Length > 0) text.Append(' '); continue; }
                if (child.Name.LocalName != "span") continue;
                int from = text.Length, before = line == null ? 0 : line.Words.Count;
                var begin = TtmlTime((string)child.Attribute("begin"));
                if (Attribute(child, "ruby") == "container")
                {
                    // Apple stores the timing on the pronunciation, but only the base is sung text.
                    foreach (var part in child.Elements().Where(x => Attribute(x, "ruby") == "base"))
                        AppendTtml(part, text, null);
                    if (!begin.HasValue)
                        begin = child.Descendants().Where(x => Attribute(x, "ruby") == "text")
                            .Select(x => TtmlTime((string)x.Attribute("begin"))).Min();
                }
                else AppendTtml(child, text, line);
                if (line == null || text.Length == from || line.Words.Count != before) continue;
                var end = TtmlTime((string)child.Attribute("end"));
                if (!begin.HasValue || begin < line.At || begin >= line.Until ||
                    (child.Attribute("end") != null && (!end.HasValue || end <= begin)) ||
                    (before > 0 && begin < line.Words[before - 1].Start)) continue;
                int last = text.Length;
                while (last > from && char.IsWhiteSpace(text[last - 1])) last--;
                if (last > from) line.Words.Add(new Word { Start = begin.Value, End = end, EndIndex = last });
            }
        }

        private sealed class TtmlTranslation
        {
            internal int Score;
            internal string Text;
            internal TtmlTranslation Background;

            internal void Consider(XElement value, XElement language)
            {
                string lang = (string)language.Attribute(XNamespace.Xml + "lang") ?? "";
                int score = lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? 3 : lang.Length == 0 ? 2 : 1;
                if (Attribute(language, "type") == "replacement") score -= 3;
                if (Text != null && Score >= score) return;
                var buffer = new StringBuilder();
                AppendTtml(value, buffer, null);
                string candidate = buffer.ToString().Trim();
                if (!VisibleText.IsMatch(candidate)) return;
                Score = score;
                Text = candidate;
            }
        }

        private static Dictionary<string, TtmlTranslation> TtmlTranslations(XElement head)
        {
            var result = new Dictionary<string, TtmlTranslation>();
            if (head == null) return result;
            foreach (var translation in head.Descendants().Where(e => e.Name.LocalName == "translation"))
                foreach (var value in translation.Elements().Where(e => e.Name.LocalName == "text"))
                {
                    string key = (string)value.Attribute("for");
                    if (string.IsNullOrWhiteSpace(key)) continue;
                    TtmlTranslation item;
                    if (!result.TryGetValue(key, out item)) result[key] = item = new TtmlTranslation();
                    item.Consider(value, translation);
                    foreach (var bg in value.Elements().Where(e => Attribute(e, "role") == "x-bg"))
                    {
                        if (item.Background == null) item.Background = new TtmlTranslation();
                        item.Background.Consider(bg, translation);
                    }
                }
            return result;
        }

        private static Line TtmlLine(XElement element, bool lineOnly, TtmlTranslation linked, Line parent = null)
        {
            var begin = TtmlTime((string)element.Attribute("begin"));
            var end = TtmlTime((string)element.Attribute("end"));
            if (element.Attribute("begin") != null && !begin.HasValue) return null;
            if (element.Attribute("end") != null && !end.HasValue) return null;
            var line = new Line { At = begin ?? 0, Until = end ?? double.PositiveInfinity };
            var text = new StringBuilder();
            AppendTtml(element, text, lineOnly ? null : line);
            line.Text = text.ToString().TrimEnd();
            if (!VisibleText.IsMatch(line.Text)) return null;
            if (line.Words.Count > 0)
            {
                // Background spans can start before or finish after the enclosing lead.
                if (!begin.HasValue) begin = line.Words[0].Start;
                var last = line.Words[line.Words.Count - 1];
                if (!end.HasValue) end = last.End;
                if (last.EndIndex < line.Text.Length && line.Text.Skip(last.EndIndex)
                    .All(c => char.IsPunctuation(c) || char.IsWhiteSpace(c)))
                    last.EndIndex = line.Text.Length;
            }
            if (parent != null)
            {
                if (!begin.HasValue) begin = parent.At;
                if (!end.HasValue) end = parent.Until;
            }
            if (!begin.HasValue) return null;
            line.At = begin.Value;
            line.Until = end ?? double.PositiveInfinity;
            if (line.At >= line.Until) return null;
            var translation = new TtmlTranslation();
            foreach (var span in element.Elements().Where(e => Attribute(e, "role") == "x-translation"))
                translation.Consider(span, span);
            if (linked != null && (translation.Text == null || linked.Score > translation.Score)) translation = linked;
            if (translation.Text != line.Text) line.Translation = translation.Text;
            return line;
        }

        internal static Lyrics ParseTtml(string source, string translated = null, string expectedId = null,
            Func<XElement, bool> acceptHeader = null, bool catalog = false)
        {
            var result = new Lyrics();
            if (string.IsNullOrWhiteSpace(source) || source.Length > 1024 * 1024) return result;
            XElement root;
            var settings = new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1024 * 1024
            };
            try
            {
                using (var reader = XmlReader.Create(new StringReader(source.TrimStart('\uFEFF')), settings))
                    root = XElement.Load(reader, LoadOptions.PreserveWhitespace);
            }
            catch (XmlException) { return result; }
            if (root.Name.LocalName != "tt" || root.Descendants().Any(e => e.Ancestors().Skip(32).Any())) return result;
            var body = root.Elements().FirstOrDefault(e => e.Name.LocalName == "body");
            if (body == null) return result;
            var head = root.Elements().FirstOrDefault(e => e.Name.LocalName == "head");
            if (acceptHeader != null && !acceptHeader(head)) return result;
            if (head != null && !string.IsNullOrEmpty(expectedId))
            {
                var ids = head.Descendants().Where(e => e.Name.LocalName == "meta" &&
                    (string)e.Attribute("key") == "ncmMusicId").Select(e => (string)e.Attribute("value")).ToList();
                if (ids.Count != 0 && !ids.Contains(expectedId)) return result;
            }
            var translations = TtmlTranslations(head);
            bool lineOnly = string.Equals(Attribute(root, "timing"), "line", StringComparison.OrdinalIgnoreCase);
            var ordered = new SortedDictionary<double, Line>();
            var backing = new List<Line>();
            var overlapping = new List<Line>();
            foreach (var p in body.Descendants().Where(e => e.Name.LocalName == "p"))
            {
                bool isBackground = Attribute(p, "role") == "x-bg";
                if (!isBackground && Auxiliary(p)) continue;
                TtmlTranslation linked;
                translations.TryGetValue(Attribute(p, "key") ?? "", out linked);
                var line = TtmlLine(p, lineOnly, linked);
                if (isBackground)
                {
                    if (line != null) backing.Add(line);
                    continue;
                }
                foreach (var bg in p.Elements().Where(e => Attribute(e, "role") == "x-bg"))
                {
                    var part = TtmlLine(bg, lineOnly, linked == null ? null : linked.Background, line);
                    if (part != null) backing.Add(part);
                }
                if (line == null) continue;
                // Preserve the original lead selection for simultaneous starts.
                Line prior;
                if (!ordered.TryGetValue(line.At, out prior)) ordered[line.At] = line;
                else
                {
                    bool replace = prior.Words.Count == 0 && line.Words.Count != 0;
                    if (prior.Text != line.Text) overlapping.Add(replace ? prior : line);
                    if (replace) ordered[line.At] = line;
                }
            }
            if (catalog && !HasText(ordered.Values, true)) return result;
            result.lines.AddRange(ordered.Values);
            for (int i = 1; i < result.lines.Count; i++)
            {
                var previous = result.lines[i - 1];
                if (!double.IsPositiveInfinity(previous.Until) && previous.Until > result.lines[i].At)
                    overlapping.Add(previous);
            }
            foreach (var part in backing.Concat(overlapping))
            {
                if (!double.IsPositiveInfinity(part.Until)) continue;
                int after = result.NextIndex(part.At);
                if (after < result.lines.Count) part.Until = result.lines[after].At;
            }
            // Prefer the most recently started active phrase within each group.
            if (backing.Count != 0) result.backing = backing.OrderByDescending(x => x.At).ToArray();
            if (overlapping.Count != 0) result.overlapping = overlapping.OrderByDescending(x => x.At).ToArray();
            return result.Finish(translated, true);
        }
    }
}
