using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Domain.Tests;

public class HadithTests
{
    [Fact]
    public void Short_hadith_fits_one_slide() =>
        TestData.ShortHadith().SplitIntoParts().Should().ContainSingle().Which.Should().Be(TestData.ShortText);

    [Fact]
    public void Long_hadith_splits_at_a_sentence_and_rejoins_verbatim()
    {
        var hadith = TestData.LongHadith();

        var parts = hadith.SplitIntoParts();

        parts.Should().HaveCount(2);
        parts.Should().AllSatisfy(p => p.Length.Should().BeLessThanOrEqualTo(Hadith.PartMaxChars));
        parts[0].Should().EndWith(".");
        string.Join(" ", parts).Should().Be(hadith.Text);
    }

    [Fact]
    public void Whitespace_is_normalised_but_wording_kept()
    {
        var hadith = Hadith.Create(TestData.Citation(), null, "  Actions   are judged\n by intentions.  ").Value;

        hadith.Text.Should().Be("Actions are judged by intentions.");
        hadith.Narrator.Should().BeEmpty();
    }

    [Fact]
    public void A_single_sentence_too_long_for_two_slides_is_rejected()
    {
        var oneSentence = string.Join(" ", Enumerable.Repeat("word", 200)) + ".";

        Hadith.Create(TestData.Citation(), null, oneSentence).Error.Code.Should().Be("Hadith.TooLong");
    }
}
