using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Gemini;

/// <summary>
/// Backgrounds from a Gemini image model through the Interactions API. It has no switch to forbid people or text, so
/// the prompt asks for neither and the approver is the final check.
/// </summary>
public sealed class GeminiImageGenerator(HttpClient http, IOptions<AppSettings> options) : IImageGenerator
{
    // The revision whose response shape is read below.
    private const string ApiRevision = "2026-05-20";

    public async Task<Result<ImageData>> GenerateAsync(string scenePrompt, StyleProfile style, CancellationToken ct)
    {
        var o = options.Value.Gemini;
        var prompt = style.BuildPrompt(scenePrompt)
            + (style.NegativePrompt.Length > 0 ? $" Strictly no {style.NegativePrompt}." : string.Empty);

        var reply = await http.PostAsync<Interaction>(
            "Gemini",
            "interactions",
            new
            {
                model = o.ImageModel,
                input = new[] { new { type = "text", text = prompt } },
                responseFormat = new { type = "image", mimeType = "image/jpeg", aspectRatio = o.ImageAspectRatio, imageSize = "1K" },
                store = true, // shows up in the logs in Google AI Studio
            },
            HttpHelper.SnakeCase,
            ct,
            ("Api-Revision", ApiRevision));
        if (reply.IsFailure) return reply.Error;

        // Draft images can appear in "thought" steps; only "model_output" holds the finished one.
        var image = reply.Value.Steps?
            .Where(s => s.Type == "model_output")
            .SelectMany(s => s.Content ?? [])
            .LastOrDefault(c => c.Type == "image" && !string.IsNullOrEmpty(c.Data));
        if (image is null)
            return Error.Failure("GeminiImage.NoImage", $"Gemini returned no image (status: {reply.Value.Status ?? "none"}); its safety filter may have blocked it.");

        return new ImageData(Convert.FromBase64String(image.Data!), image.MimeType ?? "image/jpeg");
    }

    private sealed record Interaction(string? Status, List<Step>? Steps);

    private sealed record Step(string? Type, List<StepContent>? Content);

    private sealed record StepContent(string? Type, string? Data, string? MimeType);
}
