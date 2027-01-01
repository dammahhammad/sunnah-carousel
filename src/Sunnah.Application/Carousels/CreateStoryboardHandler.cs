using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>Storyboards an accepted hadith, then hands over to asset generation. The first step that costs money.</summary>
public sealed class CreateStoryboardHandler(
    IStoryboardGenerator storyboards,
    ICarouselDraftRepository drafts,
    IUnitOfWork unitOfWork,
    IJobQueue jobs,
    IOptions<CarouselOptions> options,
    ILogger<CreateStoryboardHandler> logger)
{
    public async Task<Result> HandleAsync(Guid draftId, CancellationToken ct)
    {
        var draft = await drafts.GetAsync(draftId, ct);
        if (draft is null || draft.Status != DraftStatus.Drafting) return Result.Success();

        var storyboard = await storyboards.CreateAsync(draft.Hadith, draft.Style, ct);
        if (storyboard.IsFailure) return storyboard;

        var applied = draft.ApplyStoryboard(storyboard.Value, options.Value.ToUserTags());
        if (applied.IsFailure) return applied;

        var saved = await unitOfWork.CommitAsync(ct);
        if (saved.IsFailure) return saved;

        jobs.EnqueueGenerateAssets(draft.Id);
        logger.LogInformation("Draft {DraftId} storyboarded with {Citation}", draft.Id, draft.Hadith.Citation.Display);
        return Result.Success();
    }
}
