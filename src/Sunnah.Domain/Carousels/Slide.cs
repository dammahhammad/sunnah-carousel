using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Domain.Carousels;

public sealed class Slide
{
    private Slide() { } // EF

    internal Slide(int index, SlideRole role, SlideContent content, SlideScene scene, IReadOnlyList<InstagramUserTag> userTags)
    {
        Id = Guid.CreateVersion7();
        Index = index;
        Role = role;
        Content = content;
        ScenePrompt = scene.ScenePrompt;
        AltText = scene.AltText;
        UserTags = userTags;
    }

    public Guid Id { get; private set; }
    public int Index { get; private set; }
    public SlideRole Role { get; private set; }
    public SlideContent Content { get; private set; } = null!;
    public string ScenePrompt { get; private set; } = string.Empty;
    public string AltText { get; private set; } = string.Empty;
    public IReadOnlyList<InstagramUserTag> UserTags { get; private set; } = [];

    /// <summary>Object-storage key of the text-free background.</summary>
    public string? BackgroundKey { get; private set; }

    /// <summary>Object-storage key of the final 1080×1350 slide.</summary>
    public string? RenderedKey { get; private set; }

    public bool NeedsBackground => BackgroundKey is null;
    public bool NeedsRender => RenderedKey is null;

    internal void SetBackground(string key)
    {
        BackgroundKey = key;
        RenderedKey = null;
    }

    internal void SetRendered(string key) => RenderedKey = key;

    /// <summary>Applies a revision: a new scene needs a new background; new text needs only a re-render.</summary>
    internal void Revise(SlideContent content, SlideScene scene)
    {
        if (scene.ScenePrompt != ScenePrompt)
        {
            ScenePrompt = scene.ScenePrompt;
            BackgroundKey = null;
            RenderedKey = null;
        }

        if (content != Content)
        {
            Content = content;
            RenderedKey = null;
        }

        AltText = scene.AltText;
    }
}
