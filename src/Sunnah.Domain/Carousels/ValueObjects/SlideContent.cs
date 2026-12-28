using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels.ValueObjects;

public sealed record SlideContent
{
    private SlideContent() { }

    public string? Headline { get; private init; }
    public string Body { get; private init; } = string.Empty;
    public string? Footnote { get; private init; }

    public static Result<SlideContent> Create(SlideRole role, string? headline, string body, string? footnote)
    {
        var (headlineMax, bodyMax) = role switch
        {
            SlideRole.Hook => (0, 140),
            SlideRole.Hadith => (Hadith.NarratorMaxChars, Hadith.PartMaxChars),
            SlideRole.Reflection => (60, 320),
            SlideRole.Source => (120, 200),
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
        };
        const int footnoteMax = 200;

        headline = string.IsNullOrWhiteSpace(headline) ? null : headline.Trim();
        footnote = string.IsNullOrWhiteSpace(footnote) ? null : footnote.Trim();
        body = body?.Trim() ?? string.Empty;

        if (body.Length == 0) return CarouselErrors.SlideTextMissing(role, "body");
        if (body.Length > bodyMax) return CarouselErrors.SlideTextTooLong(role, "body", bodyMax);
        if (headline?.Length > headlineMax) return CarouselErrors.SlideTextTooLong(role, "headline", headlineMax);
        if (footnote?.Length > footnoteMax) return CarouselErrors.SlideTextTooLong(role, "footnote", footnoteMax);

        return new SlideContent { Headline = headline, Body = body, Footnote = footnote };
    }
}
