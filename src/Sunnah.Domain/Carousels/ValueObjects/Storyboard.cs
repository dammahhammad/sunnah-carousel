using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels.ValueObjects;

/// <summary>
/// The LLM's part of a carousel: hook, reflection, call to action, caption and one scene per slide.
/// It holds no hadith text; the draft places the verbatim hadith itself.
/// </summary>
public sealed record Storyboard
{
    private Storyboard(string hook, string reflection, string cta, Caption caption, IReadOnlyList<SlideScene> scenes)
    {
        Hook = hook;
        Reflection = reflection;
        Cta = cta;
        Caption = caption;
        Scenes = scenes;
    }

    public string Hook { get; }
    public string Reflection { get; }
    public string Cta { get; }
    public Caption Caption { get; }

    /// <summary>In slide order: hook, one or two hadith slides, reflection, source.</summary>
    public IReadOnlyList<SlideScene> Scenes { get; }

    public static Result<Storyboard> Create(string? hook, string? reflection, string? cta, Caption caption, IReadOnlyList<SlideScene> scenes)
    {
        if (string.IsNullOrWhiteSpace(hook)) return CarouselErrors.InvalidStoryboard("The hook is empty.");
        if (string.IsNullOrWhiteSpace(reflection)) return CarouselErrors.InvalidStoryboard("The reflection is empty.");
        if (string.IsNullOrWhiteSpace(cta)) return CarouselErrors.InvalidStoryboard("The call to action is empty.");
        if (scenes.Count is < 4 or > 5) return CarouselErrors.InvalidStoryboard("A carousel has 4 or 5 slides.");
        return new Storyboard(hook.Trim(), reflection.Trim(), cta.Trim(), caption, scenes);
    }
}
