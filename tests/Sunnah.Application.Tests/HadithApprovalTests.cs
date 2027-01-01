using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Sunnah.Application.Abstractions;
using Sunnah.Application.Carousels;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Tests;

/// <summary>The steps around the approver's decision on a hadith: asking, replacing, storyboarding, and recovering.</summary>
public class HadithApprovalTests
{
    private readonly IHadithProvider _hadiths = Substitute.For<IHadithProvider>();
    private readonly IStoryboardGenerator _storyboards = Substitute.For<IStoryboardGenerator>();
    private readonly ICarouselDraftRepository _drafts = Substitute.For<ICarouselDraftRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IJobQueue _jobs = Substitute.For<IJobQueue>();
    private readonly IApprovalChannel _approval = Substitute.For<IApprovalChannel>();
    private readonly RequestHadithApprovalHandler _ask;
    private readonly CreateStoryboardHandler _storyboard;

    public HadithApprovalTests()
    {
        _unitOfWork.CommitAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
        _approval.SendHadithForApprovalAsync(Arg.Any<HadithApprovalRequest>(), Arg.Any<CancellationToken>()).Returns(Result.Success("51"));
        var options = Options.Create(new CarouselOptions());
        _ask = new RequestHadithApprovalHandler(
            new HadithPicker(_hadiths, _drafts, options, NullLogger<HadithPicker>.Instance),
            _drafts, _unitOfWork, _approval, NullLogger<RequestHadithApprovalHandler>.Instance);
        _storyboard = new CreateStoryboardHandler(
            _storyboards, _drafts, _unitOfWork, _jobs, options, NullLogger<CreateStoryboardHandler>.Instance);
    }

    [Fact]
    public async Task A_picked_hadith_is_sent_once()
    {
        var draft = Stored(TestDrafts.HadithPicked());

        (await _ask.HandleAsync(draft.Id, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await _ask.HandleAsync(draft.Id, CancellationToken.None)).IsSuccess.Should().BeTrue();

        draft.ApprovalMessageId.Should().Be("51");
        await _approval.Received(1).SendHadithForApprovalAsync(
            Arg.Is<HadithApprovalRequest>(r => r.DraftId == draft.Id && r.Attempt == 1 && r.Hadith == draft.Hadith && r.SlideCount == 4),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_rejected_hadith_is_replaced_and_the_new_one_sent()
    {
        var draft = Stored(Rejected());
        _hadiths.GetRandomAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(TestDrafts.Hadith("2")));

        (await _ask.HandleAsync(draft.Id, CancellationToken.None)).IsSuccess.Should().BeTrue();

        draft.Status.Should().Be(DraftStatus.PendingHadithApproval);
        await _approval.Received(1).SendHadithForApprovalAsync(
            Arg.Is<HadithApprovalRequest>(r => r.Attempt == 2 && r.Hadith.Citation.HadithNumber == "2"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_replacement_already_saved_is_not_picked_again_when_sending_it_failed()
    {
        var draft = Stored(Rejected());
        _hadiths.GetRandomAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(TestDrafts.Hadith("2")));
        _approval.SendHadithForApprovalAsync(Arg.Any<HadithApprovalRequest>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<string>(Error.Failure("Telegram", "down")), Result.Success("51"));

        (await _ask.HandleAsync(draft.Id, CancellationToken.None)).IsFailure.Should().BeTrue();
        (await _ask.HandleAsync(draft.Id, CancellationToken.None)).IsSuccess.Should().BeTrue();

        await _hadiths.Received(1).GetRandomAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Finding_no_replacement_is_a_failure_so_the_approver_hears_about_it()
    {
        var draft = Stored(Rejected());
        _hadiths.GetRandomAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<Hadith>(Error.Validation("x", "unsuitable")));

        (await _ask.HandleAsync(draft.Id, CancellationToken.None)).Error.Message.Should().Contain("No suitable hadith");
    }

    [Fact]
    public async Task Nothing_is_written_until_the_hadith_is_accepted()
    {
        var draft = Stored(TestDrafts.PendingHadithApproval());

        (await _storyboard.HandleAsync(draft.Id, CancellationToken.None)).IsSuccess.Should().BeTrue();

        await _storyboards.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!, default);
        _jobs.DidNotReceiveWithAnyArgs().EnqueueGenerateAssets(default);
    }

    [Fact]
    public async Task An_accepted_hadith_is_storyboarded_and_moves_on_to_images()
    {
        var draft = Stored(TestDrafts.Drafting());
        _storyboards.CreateAsync(draft.Hadith, draft.Style, Arg.Any<CancellationToken>()).Returns(Result.Success(TestDrafts.Storyboard()));

        (await _storyboard.HandleAsync(draft.Id, CancellationToken.None)).IsSuccess.Should().BeTrue();

        draft.Status.Should().Be(DraftStatus.GeneratingAssets);
        _jobs.Received(1).EnqueueGenerateAssets(draft.Id);
    }

    [Fact]
    public async Task The_sweeper_resumes_every_step_around_the_hadith()
    {
        Guid unsent = Guid.NewGuid(), rejected = Guid.NewGuid(), accepted = Guid.NewGuid();
        _drafts.GetStuckAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(
        [
            new StuckDraft(unsent, DraftStatus.PendingHadithApproval),
            new StuckDraft(rejected, DraftStatus.HadithRejected),
            new StuckDraft(accepted, DraftStatus.Drafting),
        ]);

        await new SweepStuckDraftsHandler(_drafts, _jobs, new FakeTimeProvider(), NullLogger<SweepStuckDraftsHandler>.Instance)
            .HandleAsync(CancellationToken.None);

        _jobs.Received(1).EnqueueHadithApproval(unsent);
        _jobs.Received(1).EnqueueHadithApproval(rejected);
        _jobs.Received(1).EnqueueStoryboard(accepted);
    }

    private static CarouselDraft Rejected()
    {
        var draft = TestDrafts.PendingHadithApproval();
        draft.RejectHadith(1).IsSuccess.Should().BeTrue();
        return draft;
    }

    private CarouselDraft Stored(CarouselDraft draft)
    {
        _drafts.GetAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(draft);
        return draft;
    }
}
