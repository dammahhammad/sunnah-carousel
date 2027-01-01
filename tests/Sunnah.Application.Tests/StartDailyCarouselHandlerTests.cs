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

public class StartDailyCarouselHandlerTests
{
    private readonly IHadithProvider _hadiths = Substitute.For<IHadithProvider>();
    private readonly ICarouselDraftRepository _drafts = Substitute.For<ICarouselDraftRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IJobQueue _jobs = Substitute.For<IJobQueue>();
    private readonly IApprovalChannel _approval = Substitute.For<IApprovalChannel>();
    private readonly StartDailyCarouselHandler _handler;

    public StartDailyCarouselHandlerTests()
    {
        _unitOfWork.CommitAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
        var options = Options.Create(new CarouselOptions());
        _handler = new StartDailyCarouselHandler(
            new HadithPicker(_hadiths, _drafts, options, NullLogger<HadithPicker>.Instance), _drafts, _unitOfWork, _jobs, _approval, options,
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 25, 6, 0, 0, TimeSpan.Zero)), NullLogger<StartDailyCarouselHandler>.Instance);
    }

    [Fact]
    public async Task Does_nothing_when_today_already_has_a_draft()
    {
        _drafts.GetForDateAsync(new DateOnly(2026, 12, 25), Arg.Any<CancellationToken>()).Returns(TestDrafts.PendingApproval());

        var result = await _handler.HandleAsync(CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _hadiths.DidNotReceiveWithAnyArgs().GetRandomAsync(default);
    }

    [Fact]
    public async Task Skips_hadith_already_used_and_asks_about_the_next()
    {
        var used = TestDrafts.Hadith();
        _hadiths.GetRandomAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(used));
        _drafts.IsHadithUsedAsync(used.Citation, Arg.Any<CancellationToken>()).Returns(true, false);

        var result = await _handler.HandleAsync(CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _hadiths.Received(2).GetRandomAsync(Arg.Any<CancellationToken>());
        _drafts.Received(1).Add(Arg.Is<CarouselDraft>(d =>
            d.ScheduledFor == new DateOnly(2026, 12, 25) && d.Status == DraftStatus.PendingHadithApproval));
        _jobs.ReceivedWithAnyArgs(1).EnqueueHadithApproval(default);
        _jobs.DidNotReceiveWithAnyArgs().EnqueueStoryboard(default);
    }

    [Fact]
    public async Task Tells_the_approver_when_no_hadith_fits()
    {
        _hadiths.GetRandomAsync(Arg.Any<CancellationToken>())
            .Returns(Result.Failure<Hadith>(Error.Validation("SunnahSource.Unsuitable", "nope")));

        await _handler.HandleAsync(CancellationToken.None);

        await _approval.Received(1).SendNoticeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        _drafts.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task A_broken_hadith_source_fails_the_run_instead_of_looking_like_no_hadith_fits()
    {
        _hadiths.GetRandomAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<Hadith>(Error.Failure("Api.Http", "key refused")));

        var result = await _handler.HandleAsync(CancellationToken.None);

        result.Error.Message.Should().Be("key refused");
        await _hadiths.Received(1).GetRandomAsync(Arg.Any<CancellationToken>());
        await _approval.DidNotReceiveWithAnyArgs().SendNoticeAsync(default!, default);
    }

    [Fact]
    public async Task Giving_up_tells_the_approver_why()
    {
        await _handler.GiveUpAsync(Error.Failure("Api.Http", "the source is down"), CancellationToken.None);

        await _approval.Received(1).SendNoticeAsync(Arg.Is<string>(t => t.Contains("the source is down")), Arg.Any<CancellationToken>());
    }
}
