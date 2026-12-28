using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;
using HadithVo = Sunnah.Domain.Carousels.ValueObjects.Hadith;

namespace Sunnah.Infrastructure.Gemini;

/// <summary>
/// Storyboards with Gemini structured output. The model never receives a slot for hadith text: it only writes the
/// hook, reflection, call to action, caption, and a scene and alt text per slide.
/// </summary>
public sealed class GeminiStoryboardGenerator(HttpClient http, IOptions<AppSettings> options) : IStoryboardGenerator
{
    private const string SystemPrompt = """
        You write storyboards for a daily Instagram carousel that shares one authentic hadith.
        The system places the hadith on the slides exactly as sourced. You must never write, quote, paraphrase,
        summarise or alter the hadith's wording anywhere, and never attribute any words to the Prophet ﷺ.

        Write:
        - hook: one line (max 120 characters) that invites the reader to swipe: a question or observation about the theme.
        - reflection: 1–3 sentences (max 300 characters), practical and humble. No rulings or fatwas.
        - cta: one line (max 150 characters), e.g. invite to save, share or reflect.
        - caption: the Instagram caption (max 1800 characters). Don't restate the hadith; point readers to the slides.
          Include the reference exactly as given. At most 8 hashtags, at the end.
        - slides: exactly the number of items requested, in slide order. For each:
          - scene: a simple, concrete subject for a minimalist illustration that suits that slide (objects, nature,
            architecture, light). Never people, faces, hands, or any text, letters, calligraphy, numbers or symbols.
            The upper half must stay empty. Don't describe the art style; it is added for you. Max 300 characters.
          - altText: for screen-reader users, describe the finished slide: the scene and the gist of its text. Max 300 characters.
        """;

    public Task<Result<Storyboard>> CreateAsync(HadithVo hadith, StyleProfile style, CancellationToken ct) =>
        GenerateAsync(hadith, Context(hadith) + "\nWrite the storyboard.", ct);

    public Task<Result<Storyboard>> ReviseAsync(HadithVo hadith, Storyboard current, string feedback, StyleProfile style, CancellationToken ct)
    {
        var currentJson = JsonSerializer.Serialize(ToDto(current), HttpHelper.CamelCase);
        var prompt = $"""
            {Context(hadith)}
            Current storyboard (JSON):
            {currentJson}

            The approver asked for these changes:
            "{feedback}"

            Return the full storyboard with the changes applied. Keep every field the feedback doesn't concern exactly as
            it is, word for word, so unchanged slides aren't regenerated. The hadith text can't change: ignore any request to change it.
            """;
        return GenerateAsync(hadith, prompt, ct);
    }

    private async Task<Result<Storyboard>> GenerateAsync(HadithVo hadith, string prompt, CancellationToken ct)
    {
        var slideCount = hadith.SplitIntoParts().Count + 3;
        var request = new
        {
            systemInstruction = new { parts = new[] { new { text = SystemPrompt } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = prompt } } } },
            generationConfig = new { responseMimeType = "application/json", responseSchema = Schema(slideCount) },
            store = true, // shows up in the logs in Google AI Studio
        };

        var reply = await http.PostAsync<GenerateContentResponse>(
            "Gemini", $"models/{options.Value.Gemini.StoryboardModel}:generateContent", request, HttpHelper.CamelCase, ct);
        if (reply.IsFailure) return reply.Error;

        var candidate = reply.Value.Candidates?.FirstOrDefault();
        var json = candidate?.Content?.Parts?.FirstOrDefault(p => p.Thought != true && !string.IsNullOrEmpty(p.Text))?.Text;
        if (string.IsNullOrWhiteSpace(json))
            return Error.Failure("Gemini.Empty", $"Gemini returned no storyboard (finish reason: {candidate?.FinishReason ?? "none"}).");

        StoryboardDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<StoryboardDto>(json, HttpHelper.CamelCase);
        }
        catch (JsonException e)
        {
            return Error.Failure("Gemini.BadJson", e.Message);
        }

        return ToStoryboard(dto, hadith, slideCount);
    }

    internal static Result<Storyboard> ToStoryboard(StoryboardDto? dto, HadithVo hadith, int slideCount)
    {
        if (dto?.Slides is null || dto.Slides.Count != slideCount)
            return CarouselErrors.SceneCountMismatch(slideCount, dto?.Slides?.Count ?? 0);

        var scenes = new List<SlideScene>();
        foreach (var slide in dto.Slides)
        {
            var scene = SlideScene.Create(slide.Scene, slide.AltText);
            if (scene.IsFailure) return scene.Error;
            scenes.Add(scene.Value);
        }

        // The reference must be in the caption; add it if the model left it out.
        var captionText = (dto.Caption ?? string.Empty).Trim();
        if (!captionText.Contains(hadith.Citation.Display, StringComparison.OrdinalIgnoreCase))
            captionText = $"{captionText}\n\n— {hadith.Citation.Display}".Trim();

        var caption = Caption.Create(captionText);
        if (caption.IsFailure) return caption.Error;

        return Storyboard.Create(dto.Hook, dto.Reflection, dto.Cta, caption.Value, scenes);
    }

    private static string Context(HadithVo hadith)
    {
        var parts = hadith.SplitIntoParts();
        var plan = new StringBuilder("The carousel's slides, in order:\n1. Hook\n");
        for (var i = 0; i < parts.Count; i++)
            plan.Append($"{i + 2}. Hadith{(parts.Count > 1 ? $" (part {i + 1} of {parts.Count})" : string.Empty)}: \"{parts[i]}\"\n");
        plan.Append($"{parts.Count + 2}. Reflection\n{parts.Count + 3}. Source and call to action\n");

        return $"""
            Reference: {hadith.Citation.Display}
            Narrator line: {(hadith.Narrator.Length > 0 ? hadith.Narrator : "(none)")}
            Hadith (for your understanding only; don't copy it): {hadith.Text}

            {plan}
            """;
    }

    private static object Schema(int slideCount) => new
    {
        type = "OBJECT",
        properties = new
        {
            hook = new { type = "STRING" },
            slides = new
            {
                type = "ARRAY",
                minItems = slideCount,
                maxItems = slideCount,
                items = new
                {
                    type = "OBJECT",
                    properties = new { scene = new { type = "STRING" }, altText = new { type = "STRING" } },
                    required = new[] { "scene", "altText" },
                },
            },
            reflection = new { type = "STRING" },
            cta = new { type = "STRING" },
            caption = new { type = "STRING" },
        },
        required = new[] { "hook", "slides", "reflection", "cta", "caption" },
        propertyOrdering = new[] { "hook", "slides", "reflection", "cta", "caption" },
    };

    private static StoryboardDto ToDto(Storyboard s) => new(
        s.Hook, s.Reflection, s.Cta, s.Caption.Text, s.Scenes.Select(x => new SceneDto(x.ScenePrompt, x.AltText)).ToList());

    internal sealed record StoryboardDto(string? Hook, string? Reflection, string? Cta, string? Caption, List<SceneDto>? Slides);

    internal sealed record SceneDto(string? Scene, string? AltText);

    private sealed record GenerateContentResponse(List<Candidate>? Candidates);

    private sealed record Candidate(Content? Content, string? FinishReason);

    private sealed record Content(List<Part>? Parts);

    private sealed record Part(string? Text, bool? Thought);
}
