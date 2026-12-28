using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sunnah.Application;
using Sunnah.Application.Abstractions;
using Sunnah.Application.Tests;
using Sunnah.Domain.Carousels;

namespace Sunnah.Api.Tests;

/// <summary>Runs the real endpoints over HTTP on a free local port, with the database, storage and queue substituted.</summary>
public sealed class DraftEndpointsTests : IAsyncLifetime
{
    private readonly ICarouselDraftRepository _drafts = Substitute.For<ICarouselDraftRepository>();
    private readonly IObjectStorage _storage = Substitute.For<IObjectStorage>();
    private readonly IJobQueue _jobs = Substitute.For<IJobQueue>();
    private readonly HttpClient _http = new();
    private WebApplication _app = null!;
    private IPAddress? _pretendCallerIs;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddOptions<CarouselOptions>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_drafts).AddSingleton(_storage).AddSingleton(_jobs);
        builder.Services.AddOpenApi().AddDraftEndpoints();

        _app = builder.Build();
        _app.Use((context, next) =>
        {
            if (_pretendCallerIs is not null) context.Connection.RemoteIpAddress = _pretendCallerIs;
            return next(context);
        });
        _app.MapOpenApi();
        _app.MapDraftEndpoints();
        await _app.StartAsync();
        _http.BaseAddress = new Uri(_app.Urls.First());
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task List_returns_summaries_with_readable_statuses()
    {
        var summary = new DraftSummary(Guid.NewGuid(), new DateOnly(2026, 12, 25), DraftStatus.PendingApproval, 1, "Riyad as-Salihin 1", null);
        _drafts.ListRecentAsync(30, Arg.Any<CancellationToken>()).Returns([summary]);

        var body = await _http.GetFromJsonAsync<JsonElement>("/drafts");

        body[0].GetProperty("id").GetGuid().Should().Be(summary.Id);
        body[0].GetProperty("status").GetString().Should().Be("PendingApproval");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task List_rejects_a_limit_out_of_range(int limit)
    {
        (await _http.GetAsync($"/drafts?limit={limit}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _drafts.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Get_returns_the_draft_with_its_slides_in_order_and_image_links()
    {
        var draft = TestDrafts.PendingApproval();
        _drafts.GetAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(draft);
        _storage.GetReadUrl(Arg.Any<string>(), Arg.Any<TimeSpan>()).Returns(c => new Uri($"https://r2.test/{c.Arg<string>()}"));

        var body = await _http.GetFromJsonAsync<JsonElement>($"/drafts/{draft.Id}");

        body.GetProperty("hadith").GetProperty("text").GetString().Should().Be(draft.Hadith.Text);
        body.GetProperty("slides").EnumerateArray().Select(s => s.GetProperty("imageUrl").GetString())
            .Should().Equal("https://r2.test/slide-0", "https://r2.test/slide-1", "https://r2.test/slide-2", "https://r2.test/slide-3");
    }

    [Fact]
    public async Task Get_returns_404_for_an_unknown_draft() =>
        (await _http.GetAsync($"/drafts/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

    [Fact]
    public async Task Start_today_queues_the_daily_run()
    {
        (await _http.PostAsync("/drafts/today", null)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        _jobs.Received(1).EnqueueDailyCarousel();
    }

    [Fact]
    public async Task Start_today_is_refused_when_todays_draft_is_already_under_way()
    {
        var draft = TestDrafts.PendingApproval();
        _drafts.GetForDateAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(draft);

        (await _http.PostAsync("/drafts/today", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        _jobs.DidNotReceive().EnqueueDailyCarousel();
    }

    [Fact]
    public async Task Requests_from_another_machine_are_refused()
    {
        _pretendCallerIs = IPAddress.Parse("203.0.113.5");

        (await _http.GetAsync("/drafts")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _http.GetAsync($"/drafts/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _http.PostAsync("/drafts/today", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _drafts.ReceivedCalls().Should().BeEmpty();
        _jobs.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task The_api_document_lists_all_three_endpoints()
    {
        var paths = (await _http.GetFromJsonAsync<JsonElement>("/openapi/v1.json")).GetProperty("paths");

        paths.EnumerateObject().SelectMany(p => p.Value.EnumerateObject().Select(m => $"{m.Name} {p.Name.TrimEnd('/')}"))
            .Should().BeEquivalentTo("get /drafts", "get /drafts/{id}", "post /drafts/today");
    }
}
