using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Application.Tests;

internal static class TestDrafts
{
    public static Hadith Hadith() =>
        Domain.Carousels.ValueObjects.Hadith.Create(
            HadithCitation.Create("riyadussalihin", "Riyad as-Salihin", "1", "1", null, "https://sunnah.com/riyadussalihin:1").Value,
            "Narrated Umar:",
            "Actions are judged by intentions. Each person will have what they intended.").Value;

    public static CarouselDraft PendingApproval()
    {
        var draft = CarouselDraft.Create(new DateOnly(2026, 12, 25), Hadith(), StyleProfile.Create("test", 1, "Gouache {scene}", "").Value);
        var scenes = Enumerable.Range(0, 4).Select(i => SlideScene.Create($"scene {i}", $"alt {i}").Value).ToList();
        var storyboard = Storyboard.Create("Hook?", "Reflect.", "Save this.", Caption.Create("Caption — Riyad as-Salihin 1").Value, scenes).Value;
        draft.ApplyStoryboard(storyboard, []).IsSuccess.Should().BeTrue();
        foreach (var slide in draft.OrderedSlides)
        {
            draft.SetBackground(slide.Index, $"bg-{slide.Index}");
            draft.SetRendered(slide.Index, $"slide-{slide.Index}");
        }
        draft.MarkSentForApproval("100");
        return draft;
    }

    public static CarouselDraft Publishing()
    {
        var draft = PendingApproval();
        draft.Approve(1).IsSuccess.Should().BeTrue();
        draft.BeginPublishing();
        return draft;
    }
}
