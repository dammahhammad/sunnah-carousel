using System.Text.RegularExpressions;
using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels.ValueObjects;

/// <summary>
/// The verbatim hadith. The text is only whitespace-normalised, and the domain alone decides how it is cut
/// across slides (at sentence boundaries), so no LLM ever writes or rewrites hadith wording.
/// </summary>
public sealed partial record Hadith
{
    /// <summary>Up to this length the hadith fits on one slide.</summary>
    public const int SingleSlideMaxChars = 450;

    /// <summary>Each of the two parts must fit this when the hadith needs two slides.</summary>
    public const int PartMaxChars = 550;

    /// <summary>The narrator line is the headline of the first hadith slide.</summary>
    public const int NarratorMaxChars = 160;

    private Hadith() { }

    public HadithCitation Citation { get; private init; } = null!;

    /// <summary>The isnad line, e.g. "Narrated Abu Huraira:". Empty when the source has none.</summary>
    public string Narrator { get; private init; } = string.Empty;

    public string Text { get; private init; } = string.Empty;

    public static Result<Hadith> Create(HadithCitation citation, string? narrator, string text)
    {
        var normalized = Normalize(text);
        if (normalized.Length == 0) return CarouselErrors.HadithEmpty;
        if (Split(normalized) is null) return CarouselErrors.HadithTooLong(normalized.Length);

        var narratorLine = Normalize(narrator);
        if (narratorLine.Length > NarratorMaxChars) return CarouselErrors.NarratorTooLong(narratorLine.Length);

        return new Hadith { Citation = citation, Narrator = narratorLine, Text = normalized };
    }

    /// <summary>One or two parts whose <c>string.Join(" ", parts)</c> is exactly <see cref="Text"/>.</summary>
    public IReadOnlyList<string> SplitIntoParts() =>
        Split(Text) ?? throw new DomainException("A stored hadith no longer splits into slides.");

    internal static string Normalize(string? value) => Whitespace().Replace(value ?? string.Empty, " ").Trim();

    private static string[]? Split(string text)
    {
        if (text.Length <= SingleSlideMaxChars) return [text];

        var sentences = SentenceBreak().Split(text);
        string[]? best = null;
        for (var k = 1; k < sentences.Length; k++)
        {
            var first = string.Join(" ", sentences[..k]);
            var second = string.Join(" ", sentences[k..]);
            if (best is null || Math.Max(first.Length, second.Length) < Math.Max(best[0].Length, best[1].Length))
                best = [first, second];
        }

        return best is not null && best.All(p => p.Length <= PartMaxChars) ? best : null;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    // A single space that follows a sentence end, optionally closed by quotes or brackets.
    [GeneratedRegex(@"(?<=[.!?][""'\u201D\u2019)\]]*) ")]
    private static partial Regex SentenceBreak();
}
