using System.Text;

namespace TirelessDuty.Core;

/// <summary>Finds the translation of a finished English text, even when names and numbers were filled in. What isn't known stays English.</summary>
public sealed class Translator
{
    /// <summary>Texts with a timer in them would fill the memory.</summary>
    private const int MostRemembered = 4000;
    private const int MostSentences = 10;
    private const int DeepestNesting = 4;

    /// <summary>With fewer letters than this around the places, a name could look the same: "The Tower of Babil" isn't "3 of 5".</summary>
    private const int FewLetters = 5;

    private sealed record Pattern(string[] Parts, int[] Places, string Translation)
    {
        public int Weight { get; } = Parts.Sum(x => x.Length);

        public bool NeedsNumber { get; } = Parts.Sum(x => x.Count(char.IsLetter)) < FewLetters && !Parts.Any(x => x.Contains(':') || x.Contains('('));

        public bool Fits(string[] values) => !this.NeedsNumber || values.Any(x => x.Length > 0 && char.IsDigit(x[0]));
    }

    private static readonly char[] Leading = [' ', '\n', '.', ',', ':', ';', '('];

    private readonly Dictionary<string, string> exact = [];
    private readonly List<Pattern> patterns = [];
    private readonly Dictionary<string, string> remembered = [];
    private readonly bool keepsCase;

    /// <param name="texts">The English text and its translation. {0}, {1} and so on stand for what is filled in.</param>
    /// <param name="keepsCase">Nouns are upper case everywhere, like in German.</param>
    public Translator(IReadOnlyDictionary<string, string> texts, bool keepsCase = false)
    {
        this.keepsCase = keepsCase;
        foreach (var (english, translation) in texts)
        {
            var (parts, places) = Split(english);
            if (places.Length == 0)
                this.exact[parts[0]] = Unescape(translation);
            else if (parts.Any(x => x.Any(char.IsLetter)))
                this.patterns.Add(new Pattern(parts, places, translation));
        }

        // The one that says the most fits best.
        this.patterns.Sort((a, b) => b.Weight.CompareTo(a.Weight));
    }

    /// <summary>Whatever follows ## is an id, and stays as it is.</summary>
    public string Translate(string text)
    {
        if (this.remembered.TryGetValue(text, out var known))
            return known;
        var end = text.IndexOf("##", StringComparison.Ordinal);
        var result = end < 0 ? this.Find(text, 0) : this.Find(text[..end], 0) + text[end..];
        if (this.remembered.Count >= MostRemembered)
            this.remembered.Clear();
        return this.remembered[text] = result;
    }

    private string Find(string text, int depth)
    {
        if (depth > DeepestNesting || !text.Any(char.IsLetter))
            return text;
        var core = text.TrimStart(Leading);
        var before = text[..^core.Length];
        core = core.TrimEnd();
        var after = text[(before.Length + core.Length)..];
        return before + (this.Whole(core, depth) ?? this.Sentences(core, depth)) + after;
    }

    private string? Whole(string text, int depth)
    {
        if (text.Length == 0)
            return null;
        if (this.exact.TryGetValue(text, out var translation))
            return translation;
        // Several texts were put together, and only one of them ended with a period.
        if (text.EndsWith('.') && this.exact.TryGetValue(text[..^1], out translation))
            return translation + ".";
        if (char.IsLower(text[0]) && this.exact.TryGetValue(char.ToUpperInvariant(text[0]) + text[1..], out translation))
            return this.keepsCase || translation.Length == 0 || translation.Length > 1 && char.IsUpper(translation[1]) ? translation : char.ToLowerInvariant(translation[0]) + translation[1..];

        foreach (var pattern in this.patterns)
        {
            if (Match(pattern.Parts, text) is { } values && pattern.Fits(values))
                return this.Fill(pattern, values, depth);
        }

        return null;
    }

    /// <summary>Takes as many sentences at once as it knows.</summary>
    private string Sentences(string text, int depth)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length - 2 && starts.Count < MostSentences; i++)
        {
            if (text[i] is '.' or '!' or '?' or '\n' && (text[i + 1] is ' ' || text[i] == '\n'))
                starts.Add(text[i] == '\n' ? i + 1 : i + 2);
        }

        if (starts.Count == 1)
            return text;
        starts.Add(text.Length);
        var result = new StringBuilder();
        for (var from = 0; from < starts.Count - 1;)
        {
            var to = starts.Count - 1;
            string? found = null;
            for (; to > from; to--)
            {
                var piece = text[starts[from]..starts[to]];
                var core = piece.TrimEnd();
                if (from == 0 && to == starts.Count - 1 || core.Length == 0)
                    continue;
                found = this.Whole(core, depth);
                if (found is null && core.EndsWith('.') && this.Whole(core[..^1], depth) is { } withoutPeriod)
                    found = withoutPeriod + ".";
                if (found is null)
                    continue;
                result.Append(found).Append(piece[core.Length..]);
                break;
            }

            if (found is null)
            {
                to = from + 1;
                result.Append(text[starts[from]..starts[to]]);
            }

            from = to;
        }

        return result.ToString();
    }

    private string Fill(Pattern pattern, string[] values, int depth)
    {
        var (parts, places) = Split(pattern.Translation);
        var result = new StringBuilder(parts[0]);
        for (var i = 0; i < places.Length; i++)
        {
            var index = Array.IndexOf(pattern.Places, places[i]);
            if (index >= 0)
                result.Append(this.Find(values[index], depth + 1));
            result.Append(parts[i + 1]);
        }

        return result.ToString();
    }

    /// <summary>What was filled in between the parts, or null.</summary>
    private static string[]? Match(string[] parts, string text)
    {
        if (!text.StartsWith(parts[0], StringComparison.Ordinal))
            return null;
        var values = new string[parts.Length - 1];
        var at = parts[0].Length;
        for (var i = 1; i < parts.Length; i++)
        {
            var isLast = i == parts.Length - 1;
            var next = isLast ? text.Length - parts[i].Length : parts[i].Length > 0 ? text.IndexOf(parts[i], at, StringComparison.Ordinal) : EndOfNumber(text, at);
            if (next < at || isLast && !text.EndsWith(parts[i], StringComparison.Ordinal))
                return null;
            values[i - 1] = text[at..next];
            at = next + parts[i].Length;
        }

        return values;
    }

    /// <summary>Nothing separates two places, so the first one is taken for a number.</summary>
    private static int EndOfNumber(string text, int at)
    {
        while (at < text.Length && char.IsDigit(text[at]))
            at++;
        return at;
    }

    /// <summary>The text around the places, and the number of each place.</summary>
    private static (string[] Parts, int[] Places) Split(string text)
    {
        var parts = new List<string>();
        var places = new List<int>();
        var part = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is '{' or '}' && i + 1 < text.Length && text[i + 1] == text[i])
            {
                part.Append(text[i++]);
            }
            else if (text[i] == '{' && text.IndexOf('}', i) is > 0 and var end && int.TryParse(text.AsSpan(i + 1, end - i - 1), out var place))
            {
                parts.Add(part.ToString());
                part.Clear();
                places.Add(place);
                i = end;
            }
            else
            {
                part.Append(text[i]);
            }
        }

        parts.Add(part.ToString());
        return ([.. parts], [.. places]);
    }

    private static string Unescape(string text) => text.Replace("{{", "{").Replace("}}", "}");
}
