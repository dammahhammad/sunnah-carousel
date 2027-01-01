using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Application.Tests;

internal static class TestDrafts
{
    public static Hadith Hadith(string number = "1") =>
        Domain.Carousels.ValueObjects.Hadith.Create(
            HadithCitation.Create("riyadussalihin", "Riyad as-Salihin", number, "1", null, $"https://sunnah.com/riyadussalihin:{number}").Value,
            "Narrated Umar:",
            "Actions are judged by intentions. Each person will have what they intended.").Value;

    /// <summary>Picked, but not yet sent to the approver.</summary>
    public static CarouselDraft HadithPicked() =>
        CarouselDraft.Create(new DateOnly(2026, 12, 25), Hadith(), StyleProfile.Create("test", 1, "Gouache {scene}", "").Value);

    public static CarouselDraft PendingHadithApproval()
    {
        var draft = HadithPicked();
        draft.MarkHadithSent("50");
        return draft;
    }

    public static CarouselDraft Drafting()
    {
        var draft = PendingHadithApproval();
        draft.AcceptHadith(1).IsSuccess.Should().BeTrue();
        return draft;
    }

    public static Storyboard Storyboard()
    {
        var scenes = Enumerable.Range(0, 4).Select(i => SlideScene.Create($"scene {i}", $"alt {i}").Value).ToList();
        return Domain.Carousels.ValueObjects.Storyboard.Create(
            "Hook?", "Reflect.", "Save this.", Caption.Create("Caption — Riyad as-Salihin 1").Value, scenes).Value;
    }

    public static CarouselDraft PendingApproval()
    {
        var draft = Drafting();
        draft.ApplyStoryboard(Storyboard(), []).IsSuccess.Should().BeTrue();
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
