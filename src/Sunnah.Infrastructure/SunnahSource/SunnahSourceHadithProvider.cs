using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.SunnahSource;

/// <summary>sunnahsource.org hadith API, described in docs/sunnahsource-hadith-api-docs.md. Not the same service as sunnah.com.</summary>
public sealed partial class SunnahSourceHadithProvider(HttpClient http, IOptions<AppSettings> options) : IHadithProvider
{
    public async Task<Result<Hadith>> GetRandomAsync(CancellationToken ct)
    {
        var settings = options.Value.SunnahSource;
        var collection = settings.Collections.Keys.ElementAt(Random.Shared.Next(settings.Collections.Count));

        // The API can't pick at random, so ask for the collection's size, then for one random entry.
        var first = await GetEntryAsync(collection, 1, ct);
        if (first.IsFailure) return first.Error;
        if (first.Value.Data is not { Total: > 0 } data)
            return Error.Failure("SunnahSource.Empty", $"SunnahSource has no hadith for '{collection}'.");

        var picked = await GetEntryAsync(collection, Random.Shared.Next(data.Total) + 1, ct);
        return picked.IsFailure ? picked.Error : Map(collection, picked.Value.Data?.Hadiths?.FirstOrDefault(), settings);
    }

    /// <summary>With one hadith per page, the page number is the entry's position in the collection.</summary>
    private Task<Result<ReplyDto>> GetEntryAsync(string collection, int position, CancellationToken ct) =>
        http.GetAsync<ReplyDto>(
            "SunnahSource", $"hadith.php?lang=en&book={Uri.EscapeDataString(collection)}&limit=1&page={position}", HttpHelper.SnakeCase, ct);

    internal static Result<Hadith> Map(string collection, HadithDto? dto, SunnahSourceSettings settings)
    {
        if (dto?.HadithNumber is null) return Unsuitable("The response had no hadith or no number.");
        if (dto.Book is not null && !dto.Book.Equals(collection, StringComparison.OrdinalIgnoreCase))
            return Unsuitable($"Asked for '{collection}' but got '{dto.Book}'."); // it would be cited wrongly
        if (string.IsNullOrWhiteSpace(dto.English)) return Unsuitable("No English text.");

        var grade = dto.Grading;
        if (!string.IsNullOrWhiteSpace(grade) && !settings.AllowedGrades.Any(a => grade.Contains(a, StringComparison.OrdinalIgnoreCase)))
            return Unsuitable($"Grade '{grade}' isn't allowed.");

        // sunnahsource.org has no public page per hadith, so readers get the sunnah.com one; the collection slugs are the same.
        var name = settings.Collections.GetValueOrDefault(collection, collection);
        var citation = HadithCitation.Create(
            collection, name, dto.HadithNumber, null, grade, $"https://sunnah.com/{collection}:{dto.HadithNumber}");
        if (citation.IsFailure) return citation.Error;

        var (narrator, text) = SplitNarrator(HtmlToText(dto.English));
        return Hadith.Create(citation.Value, narrator.Length > 0 ? narrator : dto.Narrator, text);
    }

    internal static string HtmlToText(string html)
    {
        var withBreaks = LineBreakTags().Replace(html, " ");
        return WebUtility.HtmlDecode(Tags().Replace(withBreaks, string.Empty));
    }

    /// <summary>
    /// English texts often open with "Narrated X:" or "X reported:", which would repeat the narrator line.
    /// Only a short opening clause containing one of those verbs, before any quotation, is treated as the narrator.
    /// </summary>
    internal static (string Narrator, string Text) SplitNarrator(string text)
    {
        text = text.Trim();
        var colon = text.IndexOf(':');
        if (colon is <= 0 or > 160) return (string.Empty, text);

        var opening = text[..(colon + 1)];
        var isNarration = opening.Contains("narrat", StringComparison.OrdinalIgnoreCase)
            || opening.Contains("reported", StringComparison.OrdinalIgnoreCase);
        if (!isNarration || opening.IndexOfAny(['"', '\u201C']) >= 0) return (string.Empty, text);

        var rest = text[(colon + 1)..].Trim();
        return rest.Length == 0 ? (string.Empty, text) : (opening.Trim(), rest);
    }

    private static Error Unsuitable(string reason) => Error.Validation("SunnahSource.Unsuitable", reason);

    [GeneratedRegex(@"<\s*(br|/p|/div)\s*/?\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTags();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    private sealed record ReplyDto(DataDto? Data);

    private sealed record DataDto(int Total, List<HadithDto>? Hadiths);

    internal sealed record HadithDto(string? Book, string? HadithNumber, string? English, string? Narrator, string? Grading);
}
