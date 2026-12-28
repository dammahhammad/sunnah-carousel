using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels.ValueObjects;

/// <summary>The locked visual style. A draft keeps a snapshot, so changing config never alters an in-flight carousel.</summary>
public sealed record StyleProfile
{
    public const string ScenePlaceholder = "{scene}";

    private StyleProfile(string name, int version, string scenePromptTemplate, string negativePrompt)
    {
        Name = name;
        Version = version;
        ScenePromptTemplate = scenePromptTemplate;
        NegativePrompt = negativePrompt;
    }

    public string Name { get; }
    public int Version { get; }
    public string ScenePromptTemplate { get; }
    public string NegativePrompt { get; }

    public static Result<StyleProfile> Create(string? name, int version, string? scenePromptTemplate, string? negativePrompt)
    {
        if (string.IsNullOrWhiteSpace(name)) return CarouselErrors.InvalidStyle("The style has no name.");
        if (version < 1) return CarouselErrors.InvalidStyle("The style version must be 1 or more.");
        if (scenePromptTemplate is null || !scenePromptTemplate.Contains(ScenePlaceholder, StringComparison.Ordinal))
            return CarouselErrors.InvalidStyle($"The scene prompt template must contain {ScenePlaceholder}.");
        return new StyleProfile(name.Trim(), version, scenePromptTemplate.Trim(), negativePrompt?.Trim() ?? string.Empty);
    }

    public string BuildPrompt(string scene) => ScenePromptTemplate.Replace(ScenePlaceholder, scene, StringComparison.Ordinal);
}
