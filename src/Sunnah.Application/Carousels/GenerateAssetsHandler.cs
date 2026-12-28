using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>
/// Generates missing backgrounds (in parallel), renders missing slides, then sends the preview for approval.
/// Progress is saved as it goes, so a retry only redoes what is still missing.
/// </summary>
public sealed class GenerateAssetsHandler(
    ICarouselDraftRepository drafts,
    IUnitOfWork unitOfWork,
    IImageGenerator images,
    ISlideCompositor compositor,
    IObjectStorage storage,
    IApprovalChannel approval,
    IOptions<CarouselOptions> options,
    ILogger<GenerateAssetsHandler> logger)
{
    public async Task<Result> HandleAsync(Guid draftId, CancellationToken ct)
    {
        var draft = await drafts.GetAsync(draftId, ct);
        if (draft is null || draft.Status != DraftStatus.GeneratingAssets) return Result.Success();

        var ttl = options.Value.AssetUrlTtl;

        var backgrounds = await GenerateBackgroundsAsync(draft, ct);
        var saved = await unitOfWork.CommitAsync(ct);
        if (backgrounds.IsFailure) return backgrounds;
        if (saved.IsFailure) return saved;

        foreach (var slide in draft.OrderedSlides.Where(s => s.NeedsRender).ToList())
        {
            var model = new SlideRenderModel(
                slide.Role, slide.Index, draft.Slides.Count, slide.Content.Headline, slide.Content.Body, slide.Content.Footnote,
                storage.GetReadUrl(slide.BackgroundKey!, ttl));

            var rendered = await compositor.RenderSlideAsync(model, ct);
            if (rendered.IsFailure) return await SaveProgressAnd(rendered.Error, ct);

            var key = AssetKey(draft, $"slide-{slide.Index}.png");
            var put = await storage.PutAsync(key, rendered.Value.Bytes, rendered.Value.ContentType, ct);
            if (put.IsFailure) return await SaveProgressAnd(put.Error, ct);

            draft.SetRendered(slide.Index, key);
        }

        saved = await unitOfWork.CommitAsync(ct);
        if (saved.IsFailure) return saved;

        var request = new ApprovalRequest(
            draft.Id,
            draft.Revision,
            draft.OrderedSlides.Select(s => storage.GetReadUrl(s.RenderedKey!, ttl)).ToList(),
            draft.Caption!.Text,
            draft.Hadith.Citation.Display);

        var sent = await approval.SendForApprovalAsync(request, ct);
        if (sent.IsFailure) return sent;

        draft.MarkSentForApproval(sent.Value);
        logger.LogInformation("Draft {DraftId} revision {Revision} sent for approval", draft.Id, draft.Revision);
        return await unitOfWork.CommitAsync(ct);
    }

    private async Task<Result> GenerateBackgroundsAsync(CarouselDraft draft, CancellationToken ct)
    {
        var pending = draft.Slides.Where(s => s.NeedsBackground).ToList();
        if (pending.Count == 0) return Result.Success();

        // Calls run in parallel; the draft is only touched afterwards, on this thread (DbContext isn't thread-safe).
        using var gate = new SemaphoreSlim(options.Value.MaxParallelImages);
        var outcomes = await Task.WhenAll(pending.Select(s => GenerateOneAsync(draft, s, gate, ct)));

        foreach (var outcome in outcomes.Where(o => o.Key is not null))
            draft.SetBackground(outcome.Index, outcome.Key!);

        var failed = outcomes.FirstOrDefault(o => o.Key is null);
        return failed is null ? Result.Success() : Result.Failure(failed.Error);
    }

    private async Task<BackgroundOutcome> GenerateOneAsync(CarouselDraft draft, Slide slide, SemaphoreSlim gate, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var image = await images.GenerateAsync(slide.ScenePrompt, draft.Style, ct);
            if (image.IsFailure) return new(slide.Index, null, image.Error);

            var key = AssetKey(draft, $"bg-{slide.Index}");
            var put = await storage.PutAsync(key, image.Value.Bytes, image.Value.ContentType, ct);
            return put.IsFailure ? new(slide.Index, null, put.Error) : new(slide.Index, key, Error.None);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<Result> SaveProgressAnd(Error error, CancellationToken ct)
    {
        await unitOfWork.CommitAsync(ct);
        return error;
    }

    private static string AssetKey(CarouselDraft draft, string name) => $"drafts/{draft.Id}/r{draft.Revision}/{name}";

    private sealed record BackgroundOutcome(int Index, string? Key, Error Error);
}
