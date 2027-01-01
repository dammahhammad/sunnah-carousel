using System.Net;
using System.Security.Cryptography;
using Hangfire;
using Hangfire.Storage.Monitoring;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using NSubstitute;
using Sunnah.Application;
using Sunnah.Application.Abstractions;
using Sunnah.Infrastructure;

namespace Sunnah.Api.Tests;

/// <summary>The real sign-in over HTTP. Auth0 is replaced by a signing key made here, so nothing leaves this machine.</summary>
public sealed class LoginTests : IAsyncLifetime
{
    private const string Authorize = "https://tenant.test/authorize";
    private const string SessionCookie = ".AspNetCore.Cookies";

    private readonly RsaSecurityKey _auth0Key = NewKey();
    private readonly ICarouselDraftRepository _drafts = Substitute.For<ICarouselDraftRepository>();
    private readonly IJobQueue _jobs = Substitute.For<IJobQueue>();
    private readonly Dictionary<string, SetCookieHeaderValue> _cookies = [];

    // Cookies are kept by hand: the sign-in ones are marked Secure, and HttpClient won't send those over http.
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        var hangfire = Substitute.For<JobStorage>();
        hangfire.GetMonitoringApi().GetStatistics().Returns(new StatisticsDto());

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddOptions<CarouselOptions>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_drafts).AddSingleton(Substitute.For<IObjectStorage>()).AddSingleton(_jobs);
        builder.Services.AddSingleton(hangfire).AddHangfire(_ => { });
        builder.Services.AddHealthChecks();
        builder.Services.AddDraftEndpoints().AddLogin(new Auth0Settings { Domain = "tenant.test", ClientId = "client" });
        builder.Services.Configure<OpenIdConnectOptions>("Auth0", o =>
        {
            o.Configuration = new OpenIdConnectConfiguration { Issuer = "https://tenant.test/", AuthorizationEndpoint = Authorize };
            o.Configuration.SigningKeys.Add(_auth0Key);
        });

        _app = builder.Build();
        _app.MapHealth();
        _app.MapDraftEndpoints();
        _app.MapDashboard();
        _app.MapGet("/added-later", () => "secret");
        await _app.StartAsync();
        _http.BaseAddress = new Uri(_app.Urls.First());
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
    }

    [Theory]
    [InlineData("GET", "/")]
    [InlineData("GET", "/hangfire")]
    [InlineData("POST", "/hangfire/recurring/trigger")]
    [InlineData("GET", "/drafts")]
    [InlineData("POST", "/drafts/today")]
    [InlineData("GET", "/added-later")]
    public async Task Signed_out_requests_go_to_auth0(string method, string path)
    {
        var response = await SendAsync(new HttpMethod(method), path);

        ShouldGoToAuth0(response);
        _drafts.ReceivedCalls().Should().BeEmpty();
        _jobs.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_checks_open_without_signing_in(string path) =>
        (await GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.OK);

    [Fact]
    public async Task Signing_in_returns_to_the_page_that_was_asked_for_and_opens_everything()
    {
        var signedIn = await SignInAsync("/drafts", _auth0Key);

        signedIn.StatusCode.Should().Be(HttpStatusCode.Redirect);
        signedIn.Headers.Location!.ToString().Should().EndWith("/drafts");
        (await GetAsync("/drafts")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetAsync("/hangfire")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetAsync("/")).Headers.Location!.ToString().Should().Be("/hangfire");
    }

    [Fact]
    public async Task The_sign_in_outlives_the_browser_for_14_days()
    {
        await SignInAsync("/drafts", _auth0Key);

        _cookies[SessionCookie].Expires.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(14), TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task A_token_not_signed_by_auth0_is_refused()
    {
        var response = await SignInAsync("/drafts", NewKey());

        response.IsSuccessStatusCode.Should().BeFalse();
        _cookies.Should().NotContainKey(SessionCookie);
        ShouldGoToAuth0(await GetAsync("/drafts"));
    }

    [Fact]
    public async Task Logging_out_ends_both_the_app_and_the_auth0_session()
    {
        await SignInAsync("/drafts", _auth0Key);

        var response = await GetAsync("/logout");

        var logout = response.Headers.Location!;
        logout.GetLeftPart(UriPartial.Path).Should().Be("https://tenant.test/v2/logout");
        QueryHelpers.ParseQuery(logout.Query)["returnTo"].ToString().Should().Be(new Uri(_http.BaseAddress!, "/hangfire").ToString());
        ShouldGoToAuth0(await GetAsync("/drafts"));
    }

    private static void ShouldGoToAuth0(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be(Authorize);
    }

    /// <summary>Opens a page, then answers the redirect as Auth0 would: by posting a signed token to /callback.</summary>
    private async Task<HttpResponseMessage> SignInAsync(string path, SecurityKey signedWith)
    {
        var challenge = await GetAsync(path);
        ShouldGoToAuth0(challenge);
        var query = QueryHelpers.ParseQuery(challenge.Headers.Location!.Query);
        query["redirect_uri"].ToString().Should().EndWith("/callback");

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "https://tenant.test/",
            Audience = "client",
            Claims = new Dictionary<string, object> { ["sub"] = "auth0|1", ["nonce"] = query["nonce"].ToString() },
            SigningCredentials = new SigningCredentials(signedWith, SecurityAlgorithms.RsaSha256)
        });

        return await SendAsync(HttpMethod.Post, "/callback", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["state"] = query["state"].ToString(), ["id_token"] = token }));
    }

    private Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        if (_cookies.Count > 0) request.Headers.Add("Cookie", string.Join("; ", _cookies.Values.Select(c => $"{c.Name}={c.Value}")));

        var response = await _http.SendAsync(request);
        if (!response.Headers.TryGetValues("Set-Cookie", out var received)) return response;
        foreach (var cookie in received.Select(c => SetCookieHeaderValue.Parse(c)))
        {
            if (cookie.Expires < DateTimeOffset.UtcNow) _cookies.Remove(cookie.Name.ToString());
            else _cookies[cookie.Name.ToString()] = cookie;
        }

        return response;
    }

    // Every key has the same id, so a wrong one fails on its signature and not on its name.
    private static RsaSecurityKey NewKey() => new(RSA.Create(2048)) { KeyId = "key" };
}
