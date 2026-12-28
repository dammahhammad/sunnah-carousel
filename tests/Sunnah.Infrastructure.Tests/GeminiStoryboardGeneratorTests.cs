using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Infrastructure.Gemini;
using static Sunnah.Infrastructure.Gemini.GeminiStoryboardGenerator;

namespace Sunnah.Infrastructure.Tests;

public class GeminiStoryboardGeneratorTests
{
    private static readonly Sunnah.Domain.Carousels.ValueObjects.Hadith Hadith =
        Sunnah.Domain.Carousels.ValueObjects.Hadith.Create(
            HadithCitation.Create("riyadussalihin", "Riyad as-Salihin", "1", null, null, "https://sunnah.com/riyadussalihin:1").Value,
            null, "Actions are judged by intentions.").Value;

    private static StoryboardDto Dto(int slides, string caption = "A caption.") => new(
        "Hook?", "Reflect.", "Save this.", caption, Enumerable.Range(0, slides).Select(i => new SceneDto($"scene {i}", $"alt {i}")).ToList());

    [Fact]
    public void Adds_the_reference_to_the_caption_when_the_model_leaves_it_out()
    {
        var storyboard = ToStoryboard(Dto(4), Hadith, 4);

        storyboard.Value.Caption.Text.Should().EndWith("— Riyad as-Salihin 1");
    }

    [Fact]
    public void The_wrong_number_of_slides_is_an_error() =>
        ToStoryboard(Dto(3), Hadith, 4).Error.Code.Should().Be("Storyboard.SceneCountMismatch");
}
