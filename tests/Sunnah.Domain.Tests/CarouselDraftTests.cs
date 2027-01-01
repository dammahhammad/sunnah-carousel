using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;

namespace Sunnah.Domain.Tests;

public class CarouselDraftTests
{
    [Fact]
    public void A_new_draft_cannot_be_storyboarded_before_its_hadith_is_accepted()
    {
        var draft = TestData.PendingHadithApproval();

        var act = () => draft.ApplyStoryboard(TestData.StoryboardFor(draft.Hadith), []);

        act.Should().Throw<InvalidDraftTransitionException>();
        draft.AcceptHadith(1).IsSuccess.Should().BeTrue();
        draft.Status.Should().Be(DraftStatus.Drafting);
    }

    [Fact]
    public void A_rejected_hadith_is_replaced_and_remembered()
    {
        var draft = TestData.PendingHadithApproval();
        draft.RejectHadith(1).IsSuccess.Should().BeTrue();
        draft.Status.Should().Be(DraftStatus.HadithRejected);

        draft.ReplaceHadith(TestData.LongHadith());

        draft.Status.Should().Be(DraftStatus.PendingHadithApproval);
        draft.Hadith.Should().Be(TestData.LongHadith());
        draft.HadithKey.Should().Be("riyadussalihin:2");
        draft.RejectedHadithKeys.Should().Equal("riyadussalihin:1");
        draft.ApprovalMessageId.Should().BeNull("the new hadith hasn't been sent yet");
    }

    [Fact]
    public void Buttons_on_a_replaced_or_decided_hadith_change_nothing()
    {
        var draft = TestData.PendingHadithApproval();
        draft.RejectHadith(1);
        draft.ReplaceHadith(TestData.LongHadith());

        draft.AcceptHadith(1).Error.Code.Should().Be("Carousel.HadithAlreadyDecided");
        draft.Status.Should().Be(DraftStatus.PendingHadithApproval);

        draft.AcceptHadith(2).IsSuccess.Should().BeTrue();
        draft.RejectHadith(2).Error.Code.Should().Be("Carousel.HadithAlreadyDecided");
        draft.Status.Should().Be(DraftStatus.Drafting);
    }

    [Fact]
    public void Storyboard_lays_out_hook_hadith_reflection_source_with_verbatim_text()
    {
        var draft = TestData.GeneratingAssets(TestData.LongHadith());

        draft.Status.Should().Be(DraftStatus.GeneratingAssets);
        draft.OrderedSlides.Select(s => s.Role).Should().Equal(
            SlideRole.Hook, SlideRole.Hadith, SlideRole.Hadith, SlideRole.Reflection, SlideRole.Source);
        var hadithText = string.Join(" ", draft.OrderedSlides.Where(s => s.Role == SlideRole.Hadith).Select(s => s.Content.Body));
        hadithText.Should().Be(draft.Hadith.Text);
        draft.OrderedSlides.First(s => s.Role == SlideRole.Hadith).Content.Headline.Should().Be("Narrated Abu Huraira:");
    }

    [Fact]
    public void Storyboard_with_the_wrong_number_of_scenes_fails_without_changing_the_draft()
    {
        var draft = TestData.Drafting(TestData.LongHadith());
        var tooFew = TestData.StoryboardFor(TestData.ShortHadith()); // 4 scenes; the long hadith needs 5

        var result = draft.ApplyStoryboard(tooFew, []);

        result.Error.Code.Should().Be("Storyboard.SceneCountMismatch");
        draft.Status.Should().Be(DraftStatus.Drafting);
        draft.Slides.Should().BeEmpty();
    }

    [Fact]
    public void Approve_moves_a_pending_draft_to_approved()
    {
        var draft = TestData.PendingApproval();

        draft.Approve(1).IsSuccess.Should().BeTrue();

        draft.Status.Should().Be(DraftStatus.Approved);
    }

    [Fact]
    public void Approving_an_older_revision_is_rejected_as_stale()
    {
        var draft = TestData.PendingApproval();

        draft.Approve(0).Error.Code.Should().Be("Carousel.StaleRevision");
        draft.Status.Should().Be(DraftStatus.PendingApproval);
    }

    [Fact]
    public void A_second_tap_after_a_decision_is_reported_not_applied()
    {
        var draft = TestData.PendingApproval();
        draft.Approve(1);

        draft.Reject(1).Error.Code.Should().Be("Carousel.NotPendingApproval");
        draft.Status.Should().Be(DraftStatus.Approved);
    }

    [Fact]
    public void Invalid_transitions_throw()
    {
        var draft = TestData.Drafting();

        var act = () => draft.BeginPublishing();

        act.Should().Throw<InvalidDraftTransitionException>()
            .Which.Should().Match<InvalidDraftTransitionException>(e => e.From == DraftStatus.Drafting && e.To == DraftStatus.Publishing);
    }

    [Fact]
    public void Sending_for_approval_with_unrendered_slides_throws()
    {
        var draft = TestData.GeneratingAssets();

        var act = () => draft.MarkSentForApproval("1");

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Revision_clears_only_the_assets_that_changed()
    {
        var draft = TestData.PendingApproval();
        draft.RequestRevision(1, "Make the hook punchier", DateTimeOffset.UnixEpoch).IsSuccess.Should().BeTrue();
        draft.LatestFeedback.Should().Be("Make the hook punchier");

        var current = draft.CurrentStoryboard();
        var scenes = current.Scenes.ToList();
        scenes[3] = SlideScene.Create("a desert at dawn", scenes[3].AltText).Value; // new scene on the source slide
        var revised = Storyboard.Create("A punchier hook!", current.Reflection, current.Cta, current.Caption, scenes).Value;

        draft.ApplyRevision(revised).IsSuccess.Should().BeTrue();

        draft.Revision.Should().Be(2);
        draft.Status.Should().Be(DraftStatus.GeneratingAssets);
        var slides = draft.OrderedSlides.ToList();
        slides[0].Should().Match<Slide>(s => !s.NeedsBackground && s.NeedsRender);  // text changed: re-render only
        slides[1].Should().Match<Slide>(s => !s.NeedsBackground && !s.NeedsRender); // unchanged
        slides[3].Should().Match<Slide>(s => s.NeedsBackground && s.NeedsRender);   // scene changed: new background
    }

    [Fact]
    public void Feedback_on_a_stale_preview_is_rejected()
    {
        var draft = TestData.PendingApproval();

        draft.RequestRevision(7, "change it", DateTimeOffset.UnixEpoch).Error.Code.Should().Be("Carousel.StaleRevision");
    }

    [Fact]
    public void Publish_request_marker_can_be_set_and_cleared_while_publishing()
    {
        var draft = TestData.PendingApproval();
        draft.Approve(1);
        draft.BeginPublishing();

        draft.MarkPublishRequested(DateTimeOffset.UnixEpoch);
        draft.PublishRequestedAt.Should().NotBeNull();
        draft.ClearPublishRequest();
        draft.PublishRequestedAt.Should().BeNull();

        draft.MarkPublished("post-1");
        draft.Status.Should().Be(DraftStatus.Published);
        draft.ExternalPostId.Should().Be("post-1");
    }
}
