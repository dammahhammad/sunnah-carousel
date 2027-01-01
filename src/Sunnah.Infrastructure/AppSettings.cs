using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Sunnah.Infrastructure;

/// <summary>
/// Every outside service, bound to the root of the configuration. Addresses are in appsettings.json; keys and the
/// connection string belong in user secrets or environment variables, never there. Non-secret carousel settings are in CarouselOptions.
/// </summary>
public sealed class AppSettings
{
    public AppMode AppMode { get; set; }

    [ValidateObjectMembers] public PostgresSettings Postgres { get; set; } = new();

    [ValidateObjectMembers] public SunnahSourceSettings SunnahSource { get; set; } = new();

    [ValidateObjectMembers] public GeminiSettings Gemini { get; set; } = new();

    [ValidateObjectMembers] public R2Settings R2 { get; set; } = new();

    [ValidateObjectMembers] public TelegramSettings Telegram { get; set; } = new();

    [ValidateObjectMembers] public BufferSettings Buffer { get; set; } = new();

    [ValidateObjectMembers] public Auth0Settings Auth0 { get; set; } = new();
}

public enum AppMode
{
    Development,
    Production
}

public sealed class PostgresSettings
{
    /// <summary>Used by EF Core, Hangfire and the readiness check.</summary>
    [Required] public string ConnectionString { get; set; } = string.Empty;
}

/// <summary>The hadith API at sunnahsource.org. A key from sunnah.com doesn't work here, nor the other way round.</summary>
public sealed class SunnahSourceSettings
{
    [Required] public string ApiKey { get; set; } = string.Empty;
    [Required, Url] public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Collections to pick from, each as likely as the next: API slug to the name shown on the slides. Set in
    /// appsettings.json; all the slugs are listed in docs/sunnahsource-hadith-api-docs.md.
    /// </summary>
    [MinLength(1)] public Dictionary<string, string> Collections { get; set; } = [];

    /// <summary>When a hadith carries a grade, it must contain one of these words; ungraded hadith pass.</summary>
    public List<string> AllowedGrades { get; set; } = ["sahih", "hasan"];
}

public sealed class GeminiSettings
{
    [Required] public string ApiKey { get; set; } = string.Empty;
    [Required, Url] public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Confirm current model ids in Google's docs; they change often.</summary>
    [Required] public string StoryboardModel { get; set; } = "gemini-3.5-flash-lite";

    [Required] public string ImageModel { get; set; } = "gemini-3.1-flash-lite-image";

    /// <summary>Matches the 1080×1350 slides; the compositor scales the image up and crops any difference.</summary>
    [Required] public string ImageAspectRatio { get; set; } = "4:5";
}

public sealed class R2Settings
{
    [Required] public string AccountId { get; set; } = string.Empty;
    [Required] public string AccessKeyId { get; set; } = string.Empty;
    [Required] public string SecretAccessKey { get; set; } = string.Empty;
    [Required] public string Bucket { get; set; } = string.Empty;
}

public sealed class TelegramSettings
{
    /// <summary>From @BotFather. It's part of every request URL, so HttpClient logging for Telegram is turned down.</summary>
    [Required] public string BotToken { get; set; } = string.Empty;

    /// <summary>Your Telegram user id. Only updates from it are processed; in a private chat it's also the chat id.</summary>
    [Range(1, long.MaxValue)] public long ApproverUserId { get; set; }

    /// <summary>Long-poll wait; must stay below the poll client's timeout.</summary>
    [Range(1, 50)] public int PollTimeoutSeconds { get; set; } = 50;

    [Required, Url] public string BaseUrl { get; set; } = string.Empty;
}

public sealed class BufferSettings
{
    /// <summary>API key or OAuth token with the posts and <c>assets:write</c> scopes.</summary>
    [Required] public string AccessToken { get; set; } = string.Empty;

    /// <summary>From <c>query { account { organizations { id name } } }</c>.</summary>
    [Required] public string OrganizationId { get; set; } = string.Empty;

    /// <summary>The Instagram channel, from <c>query { channels(input: { organizationId: "…" }) { id name service } }</c>.</summary>
    [Required] public string ChannelId { get; set; } = string.Empty;

    public List<string> TagIds { get; set; } = [];

    /// <summary><c>automatic</c> publishes directly; Instagram personal profiles only accept <c>notification</c>.</summary>
    [Required] public string SchedulingType { get; set; } = "automatic";

    /// <summary><c>addToQueue</c>, <c>shareNext</c>, <c>shareNow</c> or <c>customScheduled</c>.</summary>
    [Required] public string Mode { get; set; } = "addToQueue";

    [Required, Url] public string GraphqlUrl { get; set; } = string.Empty;
    [Required, Url] public string UploadUrl { get; set; } = string.Empty;
}

/// <summary>The sign-in page. Neither value is a secret, and no client secret is needed.</summary>
public sealed class Auth0Settings
{
    /// <summary>For example <c>your-tenant.eu.auth0.com</c>.</summary>
    [Required, RegularExpression("[A-Za-z0-9.-]+", ErrorMessage = "Auth0:Domain must be just the host name, without https:// or a slash.")]
    public string Domain { get; set; } = string.Empty;

    [Required] public string ClientId { get; set; } = string.Empty;
}
