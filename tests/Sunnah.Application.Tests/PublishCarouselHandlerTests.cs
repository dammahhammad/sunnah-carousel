using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Sunnah.Application.Abstractions;
using Sunnah.Application.Carousels;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Tests;

public class PublishCarouselHandlerTests
{
    private readonly ICarouselDraftRepository _drafts = Substitute.For<ICarouselDraftRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ISocialPublisher _publisher = Substitute.For<ISocialPublisher>();
    private readonly IObjectStorage _storage = Substitute.For<IObjectStorage>();
    private readonly IApprovalChannel _approval = Substitute.For<IApprovalChannel>();
    private readonly PublishCarouselHandler _handler;

    public PublishCarouselHandlerTests()
    {
        _unitOfWork.CommitAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
        _storage.GetReadUrl(Arg.Any<string>(), Arg.Any<TimeSpan>()).Returns(c => new Uri($"https://r2.example/{c.Arg<string>()}"));
        _handler = new PublishCarouselHandler(
            _drafts, _unitOfWork, _publisher, _storage, _approval, Options.Create(new CarouselOptions()),
            new FakeTimeProvider(), NullLogger<PublishCarouselHandler>.Instance);
    }

    private CarouselDraft Given(CarouselDraft draft)
    {
        _drafts.GetAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(draft);
        return draft;
    }

    [Fact]
    public async Task Publishes_an_approved_draft_with_every_slide()
    {
        var draft = TestDrafts.PendingApproval();
        draft.Approve(1);
        Given(draft);
        _publisher.PublishAsync(Arg.Any<PublishRequest>(), Arg.Any<CancellationToken>()).Returns(Result.Success("post-1"));

        var result = await _handler.HandleAsync(draft.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        draft.Status.Should().Be(DraftStatus.Published);
        draft.ExternalPostId.Should().Be("post-1");
        await _publisher.Received(1).PublishAsync(Arg.Is<PublishRequest>(r => r.Assets.Count == 4 && r.IdempotencyKey == draft.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_earlier_unconfirmed_attempt_fails_the_draft_instead_of_posting_again()
    {
        var draft = Given(TestDrafts.Publishing());
        draft.MarkPublishRequested(DateTimeOffset.UnixEpoch);

        await _handler.HandleAsync(draft.Id, CancellationToken.None);

        draft.Status.Should().Be(DraftStatus.Failed);
        await _publisher.DidNotReceiveWithAnyArgs().PublishAsync(default!, default);
        await _approval.Received(1).SendNoticeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_definite_rejection_clears_the_marker_so_the_retry_can_post()
    {
        var draft = Given(TestDrafts.Publishing());
        _publisher.PublishAsync(Arg.Any<PublishRequest>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<string>(PublishErrors.NotCreated("bad input")));

        var result = await _handler.HandleAsync(draft.Id, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        draft.Status.Should().Be(DraftStatus.Publishing);
        draft.PublishRequestedAt.Should().BeNull();
    }

    [Fact]
    public async Task A_lost_response_fails_the_draft_and_asks_for_a_manual_check()
    {
        var draft = Given(TestDrafts.Publishing());
        _publisher.PublishAsync(Arg.Any<PublishRequest>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<string>(PublishErrors.OutcomeUnknown("timeout")));

        await _handler.HandleAsync(draft.Id, CancellationToken.None);

        draft.Status.Should().Be(DraftStatus.Failed);
        draft.FailureReason.Should().Contain("Check Buffer");
    }

    [Fact]
    public async Task An_already_published_draft_is_left_alone()
    {
        var draft = Given(TestDrafts.Publishing());
        draft.MarkPublished("post-1");

        await _handler.HandleAsync(draft.Id, CancellationToken.None);

        await _publisher.DidNotReceiveWithAnyArgs().PublishAsync(default!, default);
    }
}
