using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure;

/// <summary>
/// The one way to call a vendor's JSON API: sends the request, reads the reply, and turns every expected failure into a
/// <c>Result</c> error. Addresses, keys and retries belong to each HttpClient, set up in <see cref="DependencyInjection"/>.
/// Buffer's createPost is the exception: it must tell "never sent" from "may have been sent", which this can't.
/// </summary>
internal static class HttpHelper
{
    public static readonly JsonSerializerOptions CamelCase = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static readonly JsonSerializerOptions SnakeCase = new(CamelCase)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    /// <param name="api">Name used in error messages. The URL is never put in them, because Telegram's contains the bot token.</param>
    public static Task<Result<T>> GetAsync<T>(
        this HttpClient http, string api, string url, JsonSerializerOptions json, CancellationToken ct) =>
        SendAsync<T>(http, api, new HttpRequestMessage(HttpMethod.Get, url), json, ct);

    /// <inheritdoc cref="GetAsync{T}"/>
    public static Task<Result<T>> PostAsync<T>(
        this HttpClient http, string api, string url, object payload, JsonSerializerOptions json, CancellationToken ct,
        (string Name, string Value)? header = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(payload, options: json) };
        if (header is var (name, value)) request.Headers.Add(name, value);
        return SendAsync<T>(http, api, request, json, ct);
    }

    private static async Task<Result<T>> SendAsync<T>(
        HttpClient http, string api, HttpRequestMessage message, JsonSerializerOptions json, CancellationToken ct)
    {
        using var request = message;
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Accepted)
                return Error.Failure("Api.Pending", $"{api} is still processing the request.");
            if (!response.IsSuccessStatusCode)
                return Error.Failure("Api.Http", $"{api} returned {(int)response.StatusCode}: {Transient.Truncate(await response.Content.ReadAsStringAsync(ct))}");

            var reply = await response.Content.ReadFromJsonAsync<T>(json, ct);
            return reply is null ? Error.Failure("Api.Empty", $"{api} sent an empty reply.") : reply;
        }
        catch (JsonException e)
        {
            return Error.Failure("Api.Unreadable", $"{api} sent a reply that couldn't be read: {e.Message}");
        }
        catch (Exception e) when (Transient.Is(e, ct))
        {
            return Error.Failure("Api.Unavailable", $"{api} couldn't be reached: {e.Message}");
        }
    }
}
