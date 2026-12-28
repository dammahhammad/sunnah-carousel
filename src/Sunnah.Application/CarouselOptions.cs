using System.ComponentModel.DataAnnotations;
using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Application;

public sealed class CarouselOptions
{
    public const string Section = "Carousel";

    /// <summary>Hangfire cron for the daily run, evaluated in <see cref="TimeZone"/>.</summary>
    [Required] public string Cron { get; set; } = "0 6 * * *";

    /// <summary>IANA or Windows time zone id that decides what "today" is.</summary>
    [Required] public string TimeZone { get; set; } = "UTC";

    [Range(1, 30)] public int MaxHadithAttempts { get; set; } = 10;
    [Range(1, 8)] public int MaxParallelImages { get; set; } = 3;

    /// <summary>Lifetime of presigned asset URLs handed to Playwright, Telegram and Buffer.</summary>
    public TimeSpan AssetUrlTtl { get; set; } = TimeSpan.FromHours(6);

    [Required] public string StyleName { get; set; } = "gouache-minimal";
    [Range(1, int.MaxValue)] public int StyleVersion { get; set; } = 1;

    /// <summary>The locked style prompt; <c>{scene}</c> is replaced by each slide's scene.</summary>
    [Required]
    public string ScenePromptTemplate { get; set; } =
        "Minimalist gouache illustration on textured watercolour paper, muted earth tones (sand, sage, terracotta, faded indigo), " +
        "visible brush strokes and paper grain, calm and contemplative. Scene: {scene}. Composition: the upper half is calm, " +
        "empty negative space (plain sky, wall or paper texture) with nothing in it; all subject matter sits in the lower half.";

    public string NegativePrompt { get; set; } =
        "text, letters, words, calligraphy, typography, numbers, signage, watermark, signature, logo, people, human figures, faces, hands";

    /// <summary>Accounts tagged on every slide (Instagram user tags).</summary>
    public List<UserTagOptions> UserTags { get; set; } = [];

    public DateOnly Today(TimeProvider time) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(TimeZone)).DateTime);

    public StyleProfile ToStyleProfile() =>
        StyleProfile.Create(StyleName, StyleVersion, ScenePromptTemplate, NegativePrompt).Value;

    public IReadOnlyList<InstagramUserTag> ToUserTags() =>
        UserTags.Select(t => InstagramUserTag.Create(t.Username, t.X, t.Y).Value).ToList();
}

public sealed class UserTagOptions
{
    public string Username { get; set; } = string.Empty;
    public double X { get; set; } = 0.5;
    public double Y { get; set; } = 0.9;
}
