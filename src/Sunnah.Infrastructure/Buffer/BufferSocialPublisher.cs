using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Buffer;

/// <summary>
/// Buffer's GraphQL API (developers.buffer.com). Each slide is first copied to Buffer's media service, then
/// <c>createPost</c> attaches them by asset id. createPost has no idempotency key, so this adapter reports whether a
/// failed call definitely did not create a post (safe to retry) or might have.
/// </summary>
public sealed class BufferSocialPublisher(
    IHttpClientFactory httpClients,
    IOptions<AppSettings> options,
    ILogger<BufferSocialPublisher> logger) : ISocialPublisher
{
    public const string UploadClient = "buffer-upload";
    public const string GraphqlClient = "buffer-graphql";

    private const string CreatePostMutation = """
        mutation CreatePost($input: CreatePostInput!) {
          createPost(input: $input) {
            __typename
            ... on PostActionSuccess { post { id } }
            ... on MutationError { message }
          }
        }
        """;

    public async Task<Result<string>> PublishAsync(PublishRequest request, CancellationToken ct)
    {
        var o = options.Value.Buffer;

        var assets = new List<object>();
        foreach (var asset in request.Assets)
        {
            var uploaded = await UploadAsync(asset.Url, o.OrganizationId, ct);
            if (uploaded.IsFailure) return PublishErrors.NotCreated(uploaded.Error.Message);

            assets.Add(new
            {
                image = new
                {
                    id = uploaded.Value,
                    metadata = new
                    {
                        altText = asset.AltText,
                        userTags = asset.UserTags.Select(t => new { handle = t.Username, x = t.X, y = t.Y }).ToList(),
                    },
                },
            });
        }

        var input = new
        {
            channelId = o.ChannelId,
            schedulingType = o.SchedulingType,
            mode = o.Mode,
            text = request.Caption,
            assets,
            tagIds = o.TagIds.Count > 0 ? o.TagIds : null,
            // Several images on a "post" make a carousel.
            metadata = new { instagram = new { type = "post", shouldShareToFeed = true } },
        };

        // Not through HttpHelper: whether the request may have reached Buffer decides if a retry is safe.
        HttpResponseMessage response;
        try
        {
            response = await httpClients.CreateClient(GraphqlClient)
                .PostAsJsonAsync(o.GraphqlUrl, new { query = CreatePostMutation, variables = new { input } }, HttpHelper.CamelCase, ct);
        }
        catch (BrokenCircuitException e)
        {
            return PublishErrors.NotCreated($"Buffer calls are paused after repeated failures: {e.Message}"); // never sent
        }
        catch (Exception e) when (Transient.Is(e, ct))
        {
            return PublishErrors.OutcomeUnknown(e.Message); // may have reached Buffer
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if ((int)response.StatusCode >= 500)
                return PublishErrors.OutcomeUnknown($"Buffer returned {(int)response.StatusCode}: {Transient.Truncate(body)}");
            if (!response.IsSuccessStatusCode)
                return PublishErrors.NotCreated($"Buffer returned {(int)response.StatusCode}: {Transient.Truncate(body)}");

            return ReadCreatePostResult(body);
        }
    }

    internal static Result<string> ReadCreatePostResult(string body)
    {
        JsonElement root;
        try
        {
            root = JsonSerializer.Deserialize<JsonElement>(body);
        }
        catch (JsonException e)
        {
            return PublishErrors.OutcomeUnknown($"Buffer's response wasn't JSON: {e.Message}");
        }

        if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            return PublishErrors.NotCreated($"Buffer rejected the post: {errors[0].GetProperty("message").GetString()}");

        if (!root.TryGetProperty("data", out var data) || !data.TryGetProperty("createPost", out var result))
            return PublishErrors.OutcomeUnknown("Buffer's response had no createPost result.");

        var type = result.TryGetProperty("__typename", out var t) ? t.GetString() : null;
        if (type == "PostActionSuccess" && result.TryGetProperty("post", out var post) && post.TryGetProperty("id", out var id))
            return id.GetString() ?? id.ToString();

        var message = result.TryGetProperty("message", out var m) ? m.GetString() : null;
        return PublishErrors.NotCreated($"Buffer rejected the post ({type}): {message}");
    }

    private async Task<Result<string>> UploadAsync(Uri url, string organizationId, CancellationToken ct)
    {
        var upload = await httpClients.CreateClient(UploadClient).PostAsync<UploadedAsset>(
            "Buffer upload",
            options.Value.Buffer.UploadUrl,
            new { url = url.ToString(), metadata = new { filename = Path.GetFileName(url.AbsolutePath), organizationId } },
            HttpHelper.CamelCase,
            ct,
            ("Prefer", "wait=30")); // let Buffer finish processing before it answers
        if (upload.IsFailure) return upload.Error;

        var asset = upload.Value;
        if (asset.Id is null) return Error.Failure("Buffer.Upload", "Buffer's upload response had no asset id.");
        if (asset.Status is not null && !asset.Status.Equals("ready", StringComparison.OrdinalIgnoreCase))
            return Error.Failure("Buffer.UploadPending", $"Buffer image status is '{asset.Status}'; the job will retry.");

        logger.LogInformation("Uploaded {File} to Buffer as asset {AssetId}", Path.GetFileName(url.AbsolutePath), asset.Id);
        return asset.Id;
    }

    private sealed record UploadedAsset(string? Id, string? Status);
}
