using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Domain.Tests;

public class ValueObjectTests
{
    [Theory]
    [InlineData("good.handle_1", true)]
    [InlineData("@good", true)]
    [InlineData("bad handle", false)]
    [InlineData("", false)]
    public void Instagram_handles_are_validated(string handle, bool valid) =>
        InstagramUserTag.Create(handle, 0.5, 0.5).IsSuccess.Should().Be(valid);

    [Fact]
    public void User_tag_positions_must_be_between_0_and_1() =>
        InstagramUserTag.Create("someone", 1.5, 0.5).IsFailure.Should().BeTrue();

    [Fact]
    public void Captions_over_30_hashtags_are_rejected() =>
        Caption.Create(string.Join(" ", Enumerable.Range(0, 31).Select(i => $"#tag{i}"))).IsFailure.Should().BeTrue();

    [Fact]
    public void Style_template_must_have_a_scene_placeholder() =>
        StyleProfile.Create("style", 1, "no placeholder here", null).IsFailure.Should().BeTrue();

    [Fact]
    public void Citation_display_and_key() =>
        TestData.Citation("6018a").Should().Match<HadithCitation>(c => c.Display == "Riyad as-Salihin 6018a" && c.Key == "riyadussalihin:6018a");
}
