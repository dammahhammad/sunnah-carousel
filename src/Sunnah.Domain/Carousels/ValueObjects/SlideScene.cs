using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels.ValueObjects;

/// <summary>What the background shows (wrapped in the locked style prompt) and the slide's alt text.</summary>
public sealed record SlideScene
{
    public const int ScenePromptMaxChars = 600;
    public const int AltTextMaxChars = 500;

    private SlideScene(string scenePrompt, string altText)
    {
        ScenePrompt = scenePrompt;
        AltText = altText;
    }

    public string ScenePrompt { get; }
    public string AltText { get; }

    public static Result<SlideScene> Create(string? scenePrompt, string? altText)
    {
        scenePrompt = scenePrompt?.Trim() ?? string.Empty;
        altText = altText?.Trim() ?? string.Empty;
        if (scenePrompt.Length == 0) return CarouselErrors.InvalidScene("A slide has no scene description.");
        if (scenePrompt.Length > ScenePromptMaxChars) return CarouselErrors.InvalidScene($"A scene description is longer than {ScenePromptMaxChars} characters.");
        if (altText.Length == 0) return CarouselErrors.InvalidScene("A slide has no alt text.");
        if (altText.Length > AltTextMaxChars) return CarouselErrors.InvalidScene($"An alt text is longer than {AltTextMaxChars} characters.");
        return new SlideScene(scenePrompt, altText);
    }
}
