using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels.ValueObjects;

public sealed record HadithCitation
{
    private HadithCitation() { }

    /// <summary>Collection slug, e.g. <c>riyadussalihin</c>.</summary>
    public string Collection { get; private init; } = string.Empty;
    public string CollectionName { get; private init; } = string.Empty;
    /// <summary>A string: numbers can carry letters, e.g. "6018a".</summary>
    public string HadithNumber { get; private init; } = string.Empty;
    public string? BookNumber { get; private init; }
    public string? Grade { get; private init; }
    public string SourceUrl { get; private init; } = string.Empty;

    public string Display => $"{CollectionName} {HadithNumber}";

    /// <summary>Identity of the hadith across drafts; unique in the database so a hadith is never reused.</summary>
    public string Key => $"{Collection}:{HadithNumber}";

    public static Result<HadithCitation> Create(
        string collection, string collectionName, string hadithNumber, string? bookNumber, string? grade, string sourceUrl)
    {
        if (string.IsNullOrWhiteSpace(collection)) return CarouselErrors.InvalidCitation("The collection is missing.");
        if (string.IsNullOrWhiteSpace(collectionName)) return CarouselErrors.InvalidCitation("The collection name is missing.");
        if (string.IsNullOrWhiteSpace(hadithNumber)) return CarouselErrors.InvalidCitation("The hadith number is missing.");
        if (!Uri.TryCreate(sourceUrl, UriKind.Absolute, out _)) return CarouselErrors.InvalidCitation("The source URL is not absolute.");

        return new HadithCitation
        {
            Collection = collection.Trim(),
            CollectionName = collectionName.Trim(),
            HadithNumber = hadithNumber.Trim(),
            BookNumber = string.IsNullOrWhiteSpace(bookNumber) ? null : bookNumber.Trim(),
            Grade = string.IsNullOrWhiteSpace(grade) ? null : grade.Trim(),
            SourceUrl = sourceUrl,
        };
    }
}
