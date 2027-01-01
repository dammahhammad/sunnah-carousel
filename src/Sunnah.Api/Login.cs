using Auth0.AspNetCore.Authentication;
using Hangfire;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Sunnah.Infrastructure;

namespace Sunnah.Api;

/// <summary>
/// Sign-in through Auth0. Every account in the tenant gets in, so access depends on sign-up staying closed there (see the README).
/// </summary>
internal static class Login
{
    private const string DashboardPath = "/hangfire";

    public static IServiceCollection AddLogin(this IServiceCollection services, Auth0Settings settings)
    {
        services
            .AddAuthentication(o =>
            {
                o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                o.DefaultChallengeScheme = Auth0Constants.AuthenticationScheme;
            })
            .AddAuth0WebAppAuthentication(o =>
            {
                o.Domain = settings.Domain;
                o.ClientId = settings.ClientId;
            });

        // Without this the cookie is dropped when the browser closes. It lasts 14 days, renewed with use (the cookie defaults).
        services.Configure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, o =>
            o.Events.OnSigningIn = context =>
            {
                context.Properties.IsPersistent = true;
                return Task.CompletedTask;
            });

        // Applies to every address that isn't marked AllowAnonymous, including ones added later.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }

    public static void MapDashboard(this IEndpointRouteBuilder app)
    {
        // Hangfire's own check (same machine only) is removed here, so the sign-in is required explicitly as well.
        app.MapHangfireDashboardWithNoAuthorizationFilters(DashboardPath).RequireAuthorization();

        app.MapGet("/", () => TypedResults.Redirect(DashboardPath)).ExcludeFromDescription();

        // Both, because signing out of the app alone would sign you straight back in through Auth0.
        app.MapGet("/logout", () => TypedResults.SignOut(
                new AuthenticationProperties { RedirectUri = DashboardPath },
                [CookieAuthenticationDefaults.AuthenticationScheme, Auth0Constants.AuthenticationScheme]))
            .AllowAnonymous()
            .ExcludeFromDescription();
    }

    /// <summary>Open to anyone, so the host can check the app.</summary>
    public static void MapHealth(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
    }
}
