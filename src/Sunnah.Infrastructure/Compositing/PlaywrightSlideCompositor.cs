using System.Globalization;
using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Compositing;

/// <summary>
/// Renders slides by loading an HTML template into headless Chromium and screenshotting it at 1080×1350.
/// One browser is shared; each render gets its own context. Run <c>playwright.ps1 install chromium</c> once per machine.
/// </summary>
public sealed class PlaywrightSlideCompositor(ILogger<PlaywrightSlideCompositor> logger) : ISlideCompositor, IAsyncDisposable
{
    public const int Width = 1080;
    public const int Height = 1350;

    private static readonly Lazy<string> Template = new(() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Compositing", "Templates", "slide.html")));

    private readonly SemaphoreSlim _launch = new(1, 1);
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public async Task<Result<ImageData>> RenderSlideAsync(SlideRenderModel model, CancellationToken ct)
    {
        try
        {
            var browser = await GetBrowserAsync(ct);
            await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                ViewportSize = new ViewportSize { Width = Width, Height = Height },
                DeviceScaleFactor = 1,
            });
            var page = await context.NewPageAsync();
            await page.SetContentAsync(RenderHtml(model), new PageSetContentOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });

            var ready = await page.EvaluateAsync<bool>("async () => { await document.fonts.ready; return window.prepareSlide(); }");
            if (!ready) return Error.Failure("Compositor.Background", $"The background for slide {model.Index} didn't load.");

            var png = await page.ScreenshotAsync(new PageScreenshotOptions { Type = ScreenshotType.Png });
            return new ImageData(png, "image/png");
        }
        catch (Exception e) when (e is PlaywrightException or TimeoutException)
        {
            logger.LogError(e, "Rendering slide {Index} failed", model.Index);
            return Error.Failure("Compositor.Render", e.Message);
        }
    }

    internal static string RenderHtml(SlideRenderModel model) => Template.Value
        .Replace("{{role}}", model.Role.ToString().ToLowerInvariant())
        .Replace("{{background}}", WebUtility.HtmlEncode(model.BackgroundUrl.ToString()))
        .Replace("{{headline}}", WebUtility.HtmlEncode(model.Headline ?? string.Empty))
        .Replace("{{body}}", WebUtility.HtmlEncode(model.Body))
        .Replace("{{footnote}}", WebUtility.HtmlEncode(model.Footnote ?? string.Empty))
        .Replace("{{position}}", (model.Index + 1).ToString(CultureInfo.InvariantCulture))
        .Replace("{{total}}", model.Total.ToString(CultureInfo.InvariantCulture))
        // English only for now; the template already flips layout for dir="rtl" when Arabic is added.
        .Replace("{{lang}}", "en")
        .Replace("{{dir}}", "ltr");

    private async Task<IBrowser> GetBrowserAsync(CancellationToken ct)
    {
        if (_browser is { IsConnected: true }) return _browser;

        await _launch.WaitAsync(ct);
        try
        {
            if (_browser is { IsConnected: true }) return _browser;
            _playwright ??= await Playwright.CreateAsync();
            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
            return _browser;
        }
        finally
        {
            _launch.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null) await _browser.CloseAsync();
        _playwright?.Dispose();
        _launch.Dispose();
    }
}
