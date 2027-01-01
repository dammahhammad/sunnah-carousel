using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sunnah.Application.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CarouselOptions>()
            .Bind(configuration.GetSection(CarouselOptions.Section))
            .ValidateDataAnnotations()
            .Validate(o => StyleProfile.Create(o.StyleName, o.StyleVersion, o.ScenePromptTemplate, o.NegativePrompt).IsSuccess,
                $"Carousel style is invalid: ScenePromptTemplate must contain {StyleProfile.ScenePlaceholder}.")
            .Validate(o => o.UserTags.All(t => InstagramUserTag.Create(t.Username, t.X, t.Y).IsSuccess),
                "Carousel:UserTags has an invalid handle or a position outside 0..1.")
            .Validate(o => TimeZoneInfo.TryFindSystemTimeZoneById(o.TimeZone, out _), "Carousel:TimeZone is not a known time zone.")
            .ValidateOnStart();

        services.AddScoped<HadithPicker>();
        services.AddScoped<StartDailyCarouselHandler>();
        services.AddScoped<RequestHadithApprovalHandler>();
        services.AddScoped<CreateStoryboardHandler>();
        services.AddScoped<GenerateAssetsHandler>();
        services.AddScoped<ReviseCarouselHandler>();
        services.AddScoped<ProcessApprovalReplyHandler>();
        services.AddScoped<PublishCarouselHandler>();
        services.AddScoped<SweepStuckDraftsHandler>();
        services.AddScoped<FailDraftHandler>();
        return services;
    }
}
