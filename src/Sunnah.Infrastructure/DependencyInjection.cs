using System.Net;
using System.Net.Http.Headers;
using Amazon.S3;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using Sunnah.Application;
using Sunnah.Application.Abstractions;
using Sunnah.Infrastructure.Buffer;
using Sunnah.Infrastructure.Compositing;
using Sunnah.Infrastructure.Gemini;
using Sunnah.Infrastructure.Jobs;
using Sunnah.Infrastructure.Persistence;
using Sunnah.Infrastructure.Storage;
using Sunnah.Infrastructure.SunnahSource;
using Sunnah.Infrastructure.Telegram;

namespace Sunnah.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AppSettings>().Bind(configuration).ValidateDataAnnotations().ValidateOnStart();
        var connectionString = configuration.GetPostgresConnectionString();

        services.AddSingleton(TimeProvider.System);

        // Persistence
        services.AddDbContext<SunnahDbContext>(o => o.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<SunnahDbContext>());
        services.AddScoped<ICarouselDraftRepository, CarouselDraftRepository>();
        services.AddScoped<IInboundMessageStore, InboundMessageStore>();

        // Vendors
        services.AddHttpClient<IHadithProvider, SunnahSourceHadithProvider>((sp, http) =>
        {
            var o = sp.GetRequiredService<IOptions<AppSettings>>().Value.SunnahSource;
            http.BaseAddress = BaseAddress(o.BaseUrl);
            http.DefaultRequestHeaders.Add("X-API-Key", o.ApiKey);
        }).AddStandardResilienceHandler();

        services.AddHttpClient<IStoryboardGenerator, GeminiStoryboardGenerator>(ConfigureGemini).AddStandardResilienceHandler(SlowCalls);
        services.AddHttpClient<IImageGenerator, GeminiImageGenerator>(ConfigureGemini).AddStandardResilienceHandler(SlowCalls);

        services.AddSingleton<ISlideCompositor, PlaywrightSlideCompositor>();

        services.AddSingleton<IAmazonS3>(sp => R2ObjectStorage.CreateClient(sp.GetRequiredService<IOptions<AppSettings>>().Value.R2));
        services.AddSingleton<IObjectStorage, R2ObjectStorage>();

        services.AddHttpClient(TelegramApi.SendClient).AddStandardResilienceHandler();
        // No resilience handler: a long poll outlives the standard per-attempt timeout, and the poller retries itself.
        services.AddHttpClient(TelegramApi.PollClient, (sp, http) =>
            http.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<AppSettings>>().Value.Telegram.PollTimeoutSeconds + 15));
        services.AddSingleton<TelegramApi>();
        services.AddScoped<IApprovalChannel, TelegramApprovalChannel>();
        services.AddHostedService<TelegramUpdatePoller>();

        services.AddHttpClient(BufferSocialPublisher.UploadClient, ConfigureBuffer).AddStandardResilienceHandler(SlowCalls);
        // createPost has no idempotency key, so it is never retried automatically: timeout and circuit breaker only.
        services.AddHttpClient(BufferSocialPublisher.GraphqlClient, ConfigureBuffer)
            .AddResilienceHandler("buffer-graphql", pipeline => pipeline
                .AddTimeout(TimeSpan.FromSeconds(60))
                .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions()));
        services.AddScoped<ISocialPublisher, BufferSocialPublisher>();

        // Jobs
        services.AddHangfire(config => config
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(connectionString), new PostgreSqlStorageOptions { SchemaName = "hangfire" }));
        services.AddHangfireServer();
        services.AddScoped<IJobQueue, HangfireJobQueue>();

        return services;
    }

    /// <summary>Registers the daily run (in the configured time zone) and the stuck-draft sweeper.</summary>
    public static void RegisterRecurringJobs(this IServiceProvider services)
    {
        var carousel = services.GetRequiredService<IOptions<CarouselOptions>>().Value;
        var recurring = services.GetRequiredService<IRecurringJobManager>();

        recurring.AddOrUpdate<StartDailyCarouselJob>(
            "daily-carousel",
            j => j.RunAsync(null, CancellationToken.None),
            carousel.Cron,
            new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById(carousel.TimeZone) });

        recurring.AddOrUpdate<SweepStuckDraftsJob>("sweep-stuck-drafts", j => j.RunAsync(CancellationToken.None), "*/15 * * * *");
    }

    /// <summary>
    /// Read directly, without validating the other settings, so <c>dotnet ef</c> works before every key is in place.
    /// </summary>
    public static string GetPostgresConnectionString(this IConfiguration configuration) =>
        configuration.Get<AppSettings>()?.Postgres.ConnectionString is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException("Postgres:ConnectionString is missing. Set it in user secrets or as Postgres__ConnectionString.");

    // Gemini calls take tens of seconds; the circuit breaker's sampling window must be at least twice the attempt timeout.
    private static void SlowCalls(HttpStandardResilienceOptions o)
    {
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(90);
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromMinutes(3);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(5);

        // A used-up quota (429) is reported at once and left to the job's slower retries. Waiting here as long as the
        // vendor asks would run into the total timeout and hide the reason.
        o.Retry.ShouldRetryAfterHeader = false;
        o.Retry.ShouldHandle = args => ValueTask.FromResult(
            args.Outcome.Result?.StatusCode != HttpStatusCode.TooManyRequests && HttpClientResiliencePredicates.IsTransient(args.Outcome));
    }

    // Without the final slash, .NET drops the last part of the address when a path is added to it.
    private static Uri BaseAddress(string url) => new(url.TrimEnd('/') + "/");

    private static void ConfigureGemini(IServiceProvider sp, HttpClient http)
    {
        var o = sp.GetRequiredService<IOptions<AppSettings>>().Value.Gemini;
        http.BaseAddress = BaseAddress(o.BaseUrl);
        http.DefaultRequestHeaders.Add("x-goog-api-key", o.ApiKey);
    }

    private static void ConfigureBuffer(IServiceProvider sp, HttpClient http) =>
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", sp.GetRequiredService<IOptions<AppSettings>>().Value.Buffer.AccessToken);
}
