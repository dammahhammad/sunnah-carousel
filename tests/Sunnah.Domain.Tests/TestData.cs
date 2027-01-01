using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Domain.Tests;

internal static class TestData
{
    public const string ShortText = "Actions are judged by intentions. Each person will have what they intended.";

    public static HadithCitation Citation(string number = "1") =>
        HadithCitation.Create("riyadussalihin", "Riyad as-Salihin", number, "1", null, $"https://sunnah.com/riyadussalihin:{number}").Value;

    public static Hadith ShortHadith() => Hadith.Create(Citation(), "Narrated Umar:", ShortText).Value;

    /// <summary>About 600 characters in eight sentences, so it needs two slides.</summary>
    public static string LongText() =>
        string.Join(" ", Enumerable.Range(1, 8).Select(i => $"Sentence number {i} belongs to a long hadith text that carries on for a while."));

    public static Hadith LongHadith() => Hadith.Create(Citation("2"), "Narrated Abu Huraira:", LongText()).Value;

    public static StyleProfile Style() => StyleProfile.Create("test", 1, "Gouache painting of {scene}", "text, faces").Value;

    public static Storyboard StoryboardFor(Hadith hadith, string scene = "a lantern", string hook = "Ever wondered why intentions matter?")
    {
        var count = hadith.SplitIntoParts().Count + 3;
        var scenes = Enumerable.Range(0, count).Select(i => SlideScene.Create($"{scene} {i}", $"alt {i}").Value).ToList();
        return Storyboard.Create(hook, "Check your intention before you act.", "Save this for later.",
            Caption.Create("Today's hadith. — Riyad as-Salihin 1").Value, scenes).Value;
    }

    public static CarouselDraft PendingHadithApproval(Hadith? hadith = null)
    {
        var draft = CarouselDraft.Create(new DateOnly(2026, 12, 25), hadith ?? ShortHadith(), Style());
        draft.MarkHadithSent("50");
        return draft;
    }

    public static CarouselDraft Drafting(Hadith? hadith = null)
    {
        var draft = PendingHadithApproval(hadith);
        draft.AcceptHadith(1).IsSuccess.Should().BeTrue();
        return draft;
    }

    public static CarouselDraft GeneratingAssets(Hadith? hadith = null)
    {
        var draft = Drafting(hadith);
        draft.ApplyStoryboard(StoryboardFor(draft.Hadith), []).IsSuccess.Should().BeTrue();
        return draft;
    }

    public static void RenderAll(CarouselDraft draft)
    {
        foreach (var slide in draft.OrderedSlides)
        {
            if (slide.NeedsBackground) draft.SetBackground(slide.Index, $"bg-{slide.Index}");
            if (slide.NeedsRender) draft.SetRendered(slide.Index, $"slide-{slide.Index}");
        }
    }

    public static CarouselDraft PendingApproval(Hadith? hadith = null)
    {
        var draft = GeneratingAssets(hadith);
        RenderAll(draft);
        draft.MarkSentForApproval("100");
        return draft;
    }
}
