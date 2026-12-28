using System.Net;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Sunnah.Application;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;

namespace Sunnah.Api;

/// <summary>Read-only views of the drafts, plus a manual trigger for today's run. Approval stays in Telegram.</summary>
internal static class DraftEndpoints
{
    private const int DefaultLimit = 30;
    private const int MaxLimit = 100;

    // Anyone holding a presigned URL can open the image until it expires, so these are short.
    private static readonly TimeSpan ImageUrlTtl = TimeSpan.FromMinutes(15);

    public static IServiceCollection AddDraftEndpoints(this IServiceCollection services) =>
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

    public static void MapDraftEndpoints(this IEndpointRouteBuilder app)
    {
        var drafts = app.MapGroup("/drafts")
            .WithTags("Drafts")
            .AddEndpointFilter(LocalRequestsOnly)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        drafts.MapGet("/", ListAsync).WithSummary("List the most recent drafts, newest first");
        drafts.MapGet("/{id:guid}", GetAsync).WithSummary("Get one draft with its slides and change requests")
            .ProducesProblem(StatusCodes.Status404NotFound);
        drafts.MapPost("/today", StartTodayAsync).WithSummary("Start today's carousel now")
            .WithDescription("Queues the same job as the daily schedule. Returns 409 when today's draft is already past the first step.")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<IReadOnlyList<DraftSummary>>, ValidationProblem>> ListAsync(
        ICarouselDraftRepository drafts, CancellationToken ct, int limit = DefaultLimit)
    {
        if (limit is < 1 or > MaxLimit)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["limit"] = [$"Must be between 1 and {MaxLimit}."] });

        return TypedResults.Ok(await drafts.ListRecentAsync(limit, ct));
    }

    private static async Task<Results<Ok<DraftDetails>, ProblemHttpResult>> GetAsync(
        Guid id, ICarouselDraftRepository drafts, IObjectStorage storage, CancellationToken ct)
    {
        var draft = await drafts.GetAsync(id, ct);
        return draft is null
            ? TypedResults.Problem($"There is no draft {id}.", statusCode: StatusCodes.Status404NotFound)
            : TypedResults.Ok(ToDetails(draft, storage));
    }

    private static async Task<Results<Accepted, ProblemHttpResult>> StartTodayAsync(
        ICarouselDraftRepository drafts, IJobQueue jobs, IOptions<CarouselOptions> options, TimeProvider time, CancellationToken ct)
    {
        // The job itself skips a draft past Drafting; saying so here beats accepting a request that does nothing.
        var today = await drafts.GetForDateAsync(options.Value.Today(time), ct);
        if (today is not null && today.Status != DraftStatus.Drafting)
            return TypedResults.Problem(
                $"Today's draft {today.Id} already exists and is {today.Status}.", statusCode: StatusCodes.Status409Conflict);

        jobs.EnqueueDailyCarousel();
        return TypedResults.Accepted((string?)null);
    }

    /// <summary>
    /// Same rule as the Hangfire dashboard. A reverse proxy or tunnel on this machine makes every request look local,
    /// so real authentication has to come before either.
    /// </summary>
    private static async ValueTask<object?> LocalRequestsOnly(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var connection = context.HttpContext.Connection;
        var isLocal = connection.RemoteIpAddress is { } remote
            && (IPAddress.IsLoopback(remote) || remote.Equals(connection.LocalIpAddress));

        return isLocal
            ? await next(context)
            : TypedResults.Problem("Only requests from this machine are allowed.", statusCode: StatusCodes.Status403Forbidden);
    }

    private static DraftDetails ToDetails(CarouselDraft d, IObjectStorage storage) => new(
        d.Id, d.ScheduledFor, d.Status, d.Revision,
        new HadithDetails(d.Hadith.Citation.Display, d.Hadith.Citation.Grade, d.Hadith.Narrator, d.Hadith.Text, d.Hadith.Citation.SourceUrl),
        d.Caption?.Text,
        d.OrderedSlides.Select(s => new SlideDetails(
            s.Index, s.Role, s.Content.Headline, s.Content.Body, s.Content.Footnote, s.AltText,
            s.RenderedKey is null ? null : storage.GetReadUrl(s.RenderedKey, ImageUrlTtl))).ToList(),
        d.RevisionRequests.Select(r => new RevisionDetails(r.Revision, r.Feedback, r.RequestedAt)).ToList(),
        d.ExternalPostId, d.FailureReason, d.CreatedAt, d.UpdatedAt);
}

internal sealed record DraftDetails(
    Guid Id, DateOnly ScheduledFor, DraftStatus Status, int Revision, HadithDetails Hadith, string? Caption,
    IReadOnlyList<SlideDetails> Slides, IReadOnlyList<RevisionDetails> RevisionRequests,
    string? ExternalPostId, string? FailureReason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

internal sealed record HadithDetails(string Citation, string? Grade, string Narrator, string Text, string SourceUrl);

internal sealed record SlideDetails(
    int Index, SlideRole Role, string? Headline, string Body, string? Footnote, string AltText, Uri? ImageUrl);

internal sealed record RevisionDetails(int Revision, string Feedback, DateTimeOffset RequestedAt);
