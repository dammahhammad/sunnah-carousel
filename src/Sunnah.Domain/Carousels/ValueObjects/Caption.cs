using System.Text.RegularExpressions;
using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels.ValueObjects;

public sealed partial record Caption
{
    public const int MaxChars = 2200;
    public const int MaxHashtags = 30;

    private Caption(string text) => Text = text;

    public string Text { get; }

    public static Result<Caption> Create(string? text)
    {
        text = text?.Trim() ?? string.Empty;
        if (text.Length == 0) return CarouselErrors.InvalidCaption("The caption is empty.");
        if (text.Length > MaxChars) return CarouselErrors.InvalidCaption($"The caption is longer than {MaxChars} characters.");
        if (Hashtag().Count(text) > MaxHashtags) return CarouselErrors.InvalidCaption($"The caption has more than {MaxHashtags} hashtags.");
        return new Caption(text);
    }

    [GeneratedRegex(@"#\w+")]
    private static partial Regex Hashtag();
}
