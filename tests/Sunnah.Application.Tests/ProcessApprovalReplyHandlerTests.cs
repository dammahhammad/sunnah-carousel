using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Sunnah.Application.Abstractions;
using Sunnah.Application.Carousels;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Tests;

public class ProcessApprovalReplyHandlerTests
{
    private readonly ICarouselDraftRepository _drafts = Substitute.For<ICarouselDraftRepository>();
    private readonly IInboundMessageStore _inbox = Substitute.For<IInboundMessageStore>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IJobQueue _jobs = Substitute.For<IJobQueue>();
    private readonly IApprovalChannel _approval = Substitute.For<IApprovalChannel>();
    private readonly ProcessApprovalReplyHandler _handler;

    public ProcessApprovalReplyHandlerTests()
    {
        _unitOfWork.CommitAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
        _handler = new ProcessApprovalReplyHandler(
            _drafts, _inbox, _unitOfWork, _jobs, _approval, new FakeTimeProvider(), NullLogger<ProcessApprovalReplyHandler>.Instance);
    }

    private static ProcessApprovalReplyCommand Button(string payload, string updateId = "1") =>
        new("telegram", updateId, "42", ReplyKind.Button, payload, null, "100", DateTimeOffset.UnixEpoch);

    private static ProcessApprovalReplyCommand Text(string text, string? replyTo = "100") =>
        new("telegram", "2", "42", ReplyKind.Text, null, text, replyTo, DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task A_redelivered_update_is_skipped()
    {
        _inbox.ExistsAsync("telegram", "1", Arg.Any<CancellationToken>()).Returns(true);

        var result = await _handler.HandleAsync(Button("A:00000000000000000000000000000000:1"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _unitOfWork.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        _jobs.DidNotReceiveWithAnyArgs().EnqueuePublish(default);
    }

    [Fact]
    public async Task Approve_commits_then_enqueues_publishing()
    {
        var draft = TestDrafts.PendingApproval();
        _drafts.GetAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(draft);

        await _handler.HandleAsync(Button(new ApprovalPayload(ApprovalAction.Approve, draft.Id, 1).Format()), CancellationToken.None);

        draft.Status.Should().Be(DraftStatus.Approved);
        _inbox.Received(1).Add(Arg.Is<InboundMessage>(m => m.ProviderMessageId == "1" && m.DraftId == draft.Id));
        _jobs.Received(1).EnqueuePublish(draft.Id);
    }

    [Fact]
    public async Task A_stale_button_changes_nothing_and_says_why()
    {
        var draft = TestDrafts.PendingApproval();
        _drafts.GetAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(draft);

        await _handler.HandleAsync(Button(new ApprovalPayload(ApprovalAction.Approve, draft.Id, 0).Format()), CancellationToken.None);

        draft.Status.Should().Be(DraftStatus.PendingApproval);
        _jobs.DidNotReceiveWithAnyArgs().EnqueuePublish(default);
        await _approval.Received(1).SendNoticeAsync(Arg.Is<string>(s => s.Contains("revision")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Text_reply_requests_a_revision()
    {
        var draft = TestDrafts.PendingApproval();
        _drafts.GetByApprovalMessageIdAsync("100", Arg.Any<CancellationToken>()).Returns(draft);

        await _handler.HandleAsync(Text("Use a softer hook"), CancellationToken.None);

        draft.Status.Should().Be(DraftStatus.RevisionRequested);
        draft.LatestFeedback.Should().Be("Use a softer hook");
        _jobs.Received(1).EnqueueRevise(draft.Id);
    }

    [Fact]
    public async Task Bot_commands_get_help_instead_of_a_revision()
    {
        await _handler.HandleAsync(Text("/start", replyTo: null), CancellationToken.None);

        await _drafts.DidNotReceiveWithAnyArgs().GetLatestPendingAsync(default);
        _jobs.DidNotReceiveWithAnyArgs().EnqueueRevise(default);
    }

    [Fact]
    public async Task Nothing_is_enqueued_when_the_commit_fails()
    {
        var draft = TestDrafts.PendingApproval();
        _drafts.GetAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(draft);
        _unitOfWork.CommitAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure(PersistenceErrors.Concurrency));

        var result = await _handler.HandleAsync(Button(new ApprovalPayload(ApprovalAction.Approve, draft.Id, 1).Format()), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        _jobs.DidNotReceiveWithAnyArgs().EnqueuePublish(default);
    }
}
