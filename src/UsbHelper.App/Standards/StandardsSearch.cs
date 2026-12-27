using System.Text.RegularExpressions;

namespace UsbHelper.App.Standards;

/// <summary>One place found: the section, its text, and how many words apart the searched words are (less is better).</summary>
public sealed record StandardsHit(int Section, int Passage, int Spread);

/// <summary>
/// The search of the USB standards page (owner 2026-12-27). Words may be joined with "and" (also the default) and "or".
/// A section matches when it holds every word of one "or" part; words next to each other rank first, then words further
/// apart.
/// </summary>
public static partial class StandardsSearch
{
    private const int MostHits = 30;

    // Letters and numbers apart, so "100w" finds "100 W"; a word may also span two, so "emarker" finds "e-marker".
    [GeneratedRegex(@"\p{L}+|\p{Nd}+(?:[.,]\p{Nd}+)*")]
    private static partial Regex Part();

    private static string[] Words(string text) =>
        [.. Part().Matches(text).Select(match => match.Value.ToLowerInvariant())];

    /// <param name="sections">The texts of each section, in page order.</param>
    public static IReadOnlyList<StandardsHit> Find(IReadOnlyList<IReadOnlyList<string>> sections, string query)
    {
        // Each "or" part is a list of typed words, and each typed word the parts that must follow each other in the text.
        var groups = new List<List<string[]>> { new() };
        foreach (var typed in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (typed.Equals("or", StringComparison.OrdinalIgnoreCase) || typed == "|")
            {
                groups.Add([]);
            }
            else if (!typed.Equals("and", StringComparison.OrdinalIgnoreCase) && Words(typed) is { Length: > 0 } parts)
            {
                groups[^1].Add(parts);
            }
        }
        var best = new Dictionary<(int Section, int Passage), int>();
        for (var s = 0; s < sections.Count; s++)
        {
            var words = sections[s].SelectMany((text, passage) => Words(text).Select(word => (Word: word, Passage: passage))).ToList();
            foreach (var group in groups.Where(group => group.Count > 0))
            {
                var found = group.Select(parts => Enumerable.Range(0, words.Count).Where(at => Matches(words, at, parts)).ToList()).ToList();
                if (found.Any(places => places.Count == 0))
                {
                    continue;
                }
                // Around each place of each word, the nearest place of every other word.
                for (var w = 0; w < group.Count; w++)
                {
                    foreach (var at in found[w])
                    {
                        var chosen = found.Select((places, i) => i == w ? (Start: at, End: at + group[i].Length - 1)
                            : places.Select(place => (Start: place, End: place + group[i].Length - 1)).MinBy(place => Math.Abs(place.Start - at))).ToList();
                        var start = chosen.Min(place => place.Start);
                        // Words not needed between them: 0 is side by side. The same words in the typed order come before turned round.
                        var spread = Math.Max(0, chosen.Max(place => place.End) - start + 1 - group.Sum(parts => parts.Length)) * 2
                            + (chosen.Zip(chosen.Skip(1)).All(pair => pair.First.Start <= pair.Second.Start) ? 0 : 1)
                            // Words in different paragraphs are further apart than any in the same one.
                            + (words[start].Passage == words[chosen.Max(place => place.End)].Passage ? 0 : 1000);
                        var key = (s, words[start].Passage);
                        if (!best.TryGetValue(key, out var old) || spread < old)
                        {
                            best[key] = spread;
                        }
                    }
                }
            }
        }
        return [.. best.Select(hit => new StandardsHit(hit.Key.Section, hit.Key.Passage, hit.Value))
            .OrderBy(hit => hit.Spread).ThenBy(hit => hit.Section).ThenBy(hit => hit.Passage).Take(MostHits)];
    }

    // The parts one after another; the last may be only begun. A part may be two words written as one ("e-marker").
    private static bool Matches(List<(string Word, int Passage)> words, int at, string[] parts)
    {
        for (var i = 0; i < parts.Length; i++)
        {
            var last = i == parts.Length - 1;
            bool Fits(string word) => last ? word.StartsWith(parts[i], StringComparison.Ordinal) : word == parts[i];
            if (at < words.Count && Fits(words[at].Word))
            {
                at++;
            }
            else if (at + 1 < words.Count && words[at].Passage == words[at + 1].Passage
                && parts[i].StartsWith(words[at].Word, StringComparison.Ordinal) && Fits(words[at].Word + words[at + 1].Word))
            {
                at += 2;
            }
            else
            {
                return false;
            }
        }
        return true;
    }
}
