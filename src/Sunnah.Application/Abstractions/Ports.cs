using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Abstractions;

// Vendor ports. Each external service (sunnahsource.org, Gemini, Playwright, R2, Telegram, Buffer)
// sits behind one of these, so swapping a vendor means writing one Infrastructure adapter.

public interface IHadithProvider
{
    /// <summary>A random hadith. A <see cref="ErrorType.Validation"/> error means "unsuitable, try another"; any other error means the source isn't working.</summary>
    Task<Result<Hadith>> GetRandomAsync(CancellationToken ct);
}

public interface IStoryboardGenerator
{
    Task<Result<Storyboard>> CreateAsync(Hadith hadith, StyleProfile style, CancellationToken ct);

    Task<Result<Storyboard>> ReviseAsync(Hadith hadith, Storyboard current, string feedback, StyleProfile style, CancellationToken ct);
}

public interface IImageGenerator
{
    /// <summary>A text-free portrait background for <paramref name="scenePrompt"/> in the given style.</summary>
    Task<Result<ImageData>> GenerateAsync(string scenePrompt, StyleProfile style, CancellationToken ct);
}

public interface ISlideCompositor
{
    /// <summary>The final 1080×1350 PNG: the background with the slide's exact text laid over it.</summary>
    Task<Result<ImageData>> RenderSlideAsync(SlideRenderModel model, CancellationToken ct);
}

public interface IObjectStorage
{
    Task<Result> PutAsync(string key, byte[] data, string contentType, CancellationToken ct);

    /// <summary>A time-limited URL that external services (Playwright, Telegram, Buffer) can fetch.</summary>
    Uri GetReadUrl(string key, TimeSpan ttl);
}

public interface IApprovalChannel
{
    /// <summary>Sends the hadith with Accept/Reject buttons, before anything is generated; returns the message's id.</summary>
    Task<Result<string>> SendHadithForApprovalAsync(HadithApprovalRequest request, CancellationToken ct);

    /// <summary>Sends the preview with Approve/Reject buttons; returns the id of the message that carries the buttons.</summary>
    Task<Result<string>> SendForApprovalAsync(ApprovalRequest request, CancellationToken ct);

    Task<Result> SendNoticeAsync(string text, CancellationToken ct);
}

public interface ISocialPublisher
{
    /// <summary>
    /// Creates the post and returns its external id. On failure the error code tells the caller whether the post
    /// was definitely not created (<see cref="PublishErrors.NotCreatedCode"/>, safe to retry) or might exist.
    /// </summary>
    Task<Result<string>> PublishAsync(PublishRequest request, CancellationToken ct);
}

public sealed record ImageData(byte[] Bytes, string ContentType);

public sealed record SlideRenderModel(
    SlideRole Role, int Index, int Total, string? Headline, string Body, string? Footnote, Uri BackgroundUrl);

public sealed record HadithApprovalRequest(Guid DraftId, int Attempt, Hadith Hadith, int SlideCount);

public sealed record ApprovalRequest(
    Guid DraftId, int Revision, IReadOnlyList<Uri> SlideUrls, string Caption, string CitationDisplay);

public sealed record PublishRequest(Guid IdempotencyKey, string Caption, IReadOnlyList<PublishAsset> Assets);

public sealed record PublishAsset(Uri Url, string AltText, IReadOnlyList<InstagramUserTag> UserTags);

public static class PublishErrors
{
    public const string NotCreatedCode = "Publish.NotCreated";
    public const string OutcomeUnknownCode = "Publish.OutcomeUnknown";

    /// <summary>The post was definitely not created (rejected, or the request never reached the service).</summary>
    public static Error NotCreated(string message) => Error.Failure(NotCreatedCode, message);

    /// <summary>The request may have reached the service; retrying could post twice.</summary>
    public static Error OutcomeUnknown(string message) => Error.Failure(OutcomeUnknownCode, message);
}
