using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels;

/// <summary>
/// One day's carousel, from hadith to published post. Status only changes through <see cref="TransitionTo"/>.
/// Methods driven by our own pipeline throw on misuse (a bug); methods driven by the approver's input return
/// <see cref="Result"/>, because a stale or duplicate tap is an expected outcome.
/// </summary>
public sealed class CarouselDraft
{
    public const int FeedbackMaxChars = 1000;

    private readonly List<Slide> _slides = [];
    private readonly List<RevisionRequest> _revisionRequests = [];

    private CarouselDraft() { } // EF

    public Guid Id { get; private set; }
    public DateOnly ScheduledFor { get; private set; }
    public DraftStatus Status { get; private set; }

    /// <summary>Starts at 1 and goes up with each applied revision; approval buttons carry it.</summary>
    public int Revision { get; private set; }

    public Hadith Hadith { get; private set; } = null!;

    /// <summary><see cref="HadithCitation.Key"/>, unique across drafts so a hadith is never posted twice.</summary>
    public string HadithKey { get; private set; } = string.Empty;

    /// <summary>Keys of the hadith the approver refused for this day, so they never come back.</summary>
    public string[] RejectedHadithKeys { get; private set; } = [];

    public StyleProfile Style { get; private set; } = null!;
    public Caption? Caption { get; private set; }
    public IReadOnlyList<Slide> Slides => _slides;
    public IReadOnlyList<RevisionRequest> RevisionRequests => _revisionRequests;

    /// <summary>The message with the buttons now waiting for an answer, about the hadith or about the preview.</summary>
    public string? ApprovalMessageId { get; private set; }

    public DateTimeOffset? PublishRequestedAt { get; private set; }
    public string? ExternalPostId { get; private set; }
    public string? FailureReason { get; private set; }

    // Set by the persistence layer on save.
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool CanFail => DraftTransitions.IsAllowed(Status, DraftStatus.Failed);

    public string? LatestFeedback =>
        _revisionRequests.Where(r => r.Revision == Revision).Select(r => r.Feedback).LastOrDefault();

    /// <summary>1 for the day's first hadith, 2 for its replacement, and so on; the hadith buttons carry it.</summary>
    public int HadithAttempt => RejectedHadithKeys.Length + 1;

    /// <summary>Hook, hadith part(s), reflection and source.</summary>
    public int SlideCount => Hadith.SplitIntoParts().Count + 3;

    public IEnumerable<Slide> OrderedSlides => _slides.OrderBy(s => s.Index);

    public static CarouselDraft Create(DateOnly scheduledFor, Hadith hadith, StyleProfile style) => new()
    {
        Id = Guid.CreateVersion7(),
        ScheduledFor = scheduledFor,
        Status = DraftStatus.PendingHadithApproval,
        Revision = 1,
        Hadith = hadith,
        HadithKey = hadith.Citation.Key,
        Style = style,
    };

    // ---- Pipeline (throws on misuse) ----

    public void MarkHadithSent(string approvalMessageId)
    {
        RequireStatus(DraftStatus.PendingHadithApproval, nameof(MarkHadithSent));
        ApprovalMessageId = approvalMessageId;
    }

    /// <summary>Swaps in another hadith after a refusal. It still has to be sent to the approver.</summary>
    public void ReplaceHadith(Hadith hadith)
    {
        Require(DraftStatus.HadithRejected, DraftStatus.PendingHadithApproval);
        RejectedHadithKeys = [.. RejectedHadithKeys, HadithKey];
        Hadith = hadith;
        HadithKey = hadith.Citation.Key;
        TransitionTo(DraftStatus.PendingHadithApproval);
    }

    /// <summary>Lays out the slides from the first storyboard. Fails if the LLM output doesn't fit the slide limits.</summary>
    public Result ApplyStoryboard(Storyboard storyboard, IReadOnlyList<InstagramUserTag> userTags)
    {
        Require(DraftStatus.Drafting, DraftStatus.GeneratingAssets);

        var specs = BuildSlideSpecs(storyboard);
        if (specs.IsFailure) return specs.Error;

        _slides.Clear();
        foreach (var (spec, index) in specs.Value.Select((s, i) => (s, i)))
            _slides.Add(new Slide(index, spec.Role, spec.Content, spec.Scene, userTags));

        Caption = storyboard.Caption;
        TransitionTo(DraftStatus.GeneratingAssets);
        return Result.Success();
    }

    /// <summary>Applies a revised storyboard; only slides whose scene or text changed lose their assets.</summary>
    public Result ApplyRevision(Storyboard storyboard)
    {
        Require(DraftStatus.RevisionRequested, DraftStatus.GeneratingAssets);

        var specs = BuildSlideSpecs(storyboard);
        if (specs.IsFailure) return specs.Error;

        var slides = OrderedSlides.ToList();
        if (slides.Count != specs.Value.Count)
            throw new DomainException($"Draft {Id} has {slides.Count} slides but the revision has {specs.Value.Count}.");

        for (var i = 0; i < slides.Count; i++)
            slides[i].Revise(specs.Value[i].Content, specs.Value[i].Scene);

        Caption = storyboard.Caption;
        Revision++;
        ApprovalMessageId = null;
        TransitionTo(DraftStatus.GeneratingAssets);
        return Result.Success();
    }

    /// <summary>Rebuilds the storyboard currently on the slides, for the revision prompt.</summary>
    public Storyboard CurrentStoryboard()
    {
        if (_slides.Count == 0 || Caption is null) throw new DomainException($"Draft {Id} has no storyboard yet.");

        var slides = OrderedSlides.ToList();
        var scenes = slides.Select(s => SlideScene.Create(s.ScenePrompt, s.AltText).Value).ToList();
        string BodyOf(SlideRole role) => slides.First(s => s.Role == role).Content.Body;

        return Storyboard.Create(BodyOf(SlideRole.Hook), BodyOf(SlideRole.Reflection), BodyOf(SlideRole.Source), Caption, scenes).Value;
    }

    public void SetBackground(int index, string key)
    {
        RequireStatus(DraftStatus.GeneratingAssets, nameof(SetBackground));
        SlideAt(index).SetBackground(key);
    }

    public void SetRendered(int index, string key)
    {
        RequireStatus(DraftStatus.GeneratingAssets, nameof(SetRendered));
        var slide = SlideAt(index);
        if (slide.NeedsBackground) throw new DomainException($"Slide {index} of draft {Id} has no background to render on.");
        slide.SetRendered(key);
    }

    public void MarkSentForApproval(string approvalMessageId)
    {
        Require(DraftStatus.GeneratingAssets, DraftStatus.PendingApproval);
        if (_slides.Any(s => s.NeedsRender)) throw new DomainException($"Draft {Id} was sent for approval with unrendered slides.");
        ApprovalMessageId = approvalMessageId;
        TransitionTo(DraftStatus.PendingApproval);
    }

    public void BeginPublishing() => TransitionTo(DraftStatus.Publishing);

    /// <summary>Recorded before calling the publisher, so a retry can tell an attempt may already have created the post.</summary>
    public void MarkPublishRequested(DateTimeOffset at)
    {
        RequireStatus(DraftStatus.Publishing, nameof(MarkPublishRequested));
        PublishRequestedAt = at;
    }

    /// <summary>The publisher reported the post was definitely not created, so a retry is safe.</summary>
    public void ClearPublishRequest()
    {
        RequireStatus(DraftStatus.Publishing, nameof(ClearPublishRequest));
        PublishRequestedAt = null;
    }

    public void MarkPublished(string externalPostId)
    {
        TransitionTo(DraftStatus.Published);
        ExternalPostId = externalPostId;
    }

    public void Fail(string reason)
    {
        TransitionTo(DraftStatus.Failed);
        FailureReason = reason.Length > 1000 ? reason[..1000] : reason;
    }

    // ---- Approver input (Result) ----

    public Result AcceptHadith(int attempt) => DecideHadith(attempt, DraftStatus.Drafting);

    public Result RejectHadith(int attempt) => DecideHadith(attempt, DraftStatus.HadithRejected);

    public Result Approve(int revision) => Decide(revision, DraftStatus.Approved);

    public Result Reject(int revision) => Decide(revision, DraftStatus.Rejected);

    public Result RequestRevision(int revision, string feedback, DateTimeOffset at)
    {
        var check = CheckPendingRevision(revision);
        if (check.IsFailure) return check;

        feedback = feedback.Trim();
        if (feedback.Length == 0) return CarouselErrors.InvalidFeedback("The feedback is empty.");
        if (feedback.Length > FeedbackMaxChars) return CarouselErrors.InvalidFeedback($"Keep feedback under {FeedbackMaxChars} characters.");

        _revisionRequests.Add(new RevisionRequest(Revision, feedback, at));
        TransitionTo(DraftStatus.RevisionRequested);
        return Result.Success();
    }

    private Result DecideHadith(int attempt, DraftStatus decision)
    {
        if (Status != DraftStatus.PendingHadithApproval || attempt != HadithAttempt) return CarouselErrors.HadithAlreadyDecided;
        ApprovalMessageId = null;
        TransitionTo(decision);
        return Result.Success();
    }

    private Result Decide(int revision, DraftStatus decision)
    {
        var check = CheckPendingRevision(revision);
        if (check.IsFailure) return check;
        TransitionTo(decision);
        return Result.Success();
    }

    private Result CheckPendingRevision(int revision)
    {
        if (Status != DraftStatus.PendingApproval) return CarouselErrors.NotPendingApproval(Status);
        if (revision != Revision) return CarouselErrors.StaleRevision(revision, Revision);
        return Result.Success();
    }

    // ---- Internals ----

    private sealed record SlideSpec(SlideRole Role, SlideContent Content, SlideScene Scene);

    private Result<List<SlideSpec>> BuildSlideSpecs(Storyboard storyboard)
    {
        var parts = Hadith.SplitIntoParts();
        if (storyboard.Scenes.Count != SlideCount)
            return CarouselErrors.SceneCountMismatch(SlideCount, storyboard.Scenes.Count);

        var contents = new List<(SlideRole Role, Result<SlideContent> Content)>
        {
            (SlideRole.Hook, SlideContent.Create(SlideRole.Hook, null, storyboard.Hook, null)),
        };
        for (var i = 0; i < parts.Count; i++)
        {
            var narrator = i == 0 && Hadith.Narrator.Length > 0 ? Hadith.Narrator : null;
            contents.Add((SlideRole.Hadith, SlideContent.Create(SlideRole.Hadith, narrator, parts[i], Hadith.Citation.Display)));
        }
        contents.Add((SlideRole.Reflection, SlideContent.Create(SlideRole.Reflection, "Reflection", storyboard.Reflection, null)));
        contents.Add((SlideRole.Source, SlideContent.Create(SlideRole.Source, Hadith.Citation.Display, storyboard.Cta, Hadith.Citation.SourceUrl)));

        var failed = contents.FirstOrDefault(c => c.Content.IsFailure);
        if (failed.Content is not null) return failed.Content.Error;

        // The verbatim guarantee: the hadith slides together are exactly the source text.
        var placed = string.Join(" ", contents.Where(c => c.Role == SlideRole.Hadith).Select(c => c.Content.Value.Body));
        if (placed != Hadith.Text) throw new DomainException($"Draft {Id}: the hadith slides no longer match the source text verbatim.");

        return contents.Select((c, i) => new SlideSpec(c.Role, c.Content.Value, storyboard.Scenes[i])).ToList();
    }

    private Slide SlideAt(int index) =>
        _slides.SingleOrDefault(s => s.Index == index) ?? throw new DomainException($"Draft {Id} has no slide {index}.");

    private void Require(DraftStatus expected, DraftStatus next)
    {
        if (Status != expected) throw new InvalidDraftTransitionException(Id, Status, next);
    }

    private void RequireStatus(DraftStatus expected, string operation)
    {
        if (Status != expected) throw new DomainException($"Draft {Id}: {operation} needs status {expected} but it is {Status}.");
    }

    private void TransitionTo(DraftStatus next)
    {
        if (!DraftTransitions.IsAllowed(Status, next)) throw new InvalidDraftTransitionException(Id, Status, next);
        Status = next;
    }
}
