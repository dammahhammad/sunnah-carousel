using System.Net;
using Microsoft.Extensions.Options;
using Sunnah.Domain.Common;
using Sunnah.Infrastructure.SunnahSource;
using static Sunnah.Infrastructure.SunnahSource.SunnahSourceHadithProvider;

namespace Sunnah.Infrastructure.Tests;

public class SunnahSourceHadithProviderTests
{
    private static readonly SunnahSourceSettings Settings = new() { Collections = { ["riyadussalihin"] = "Riyad as-Salihin" } };

    [Fact]
    public async Task Asks_for_the_collection_size_then_one_random_hadith_from_it()
    {
        // Same shape as the sample in docs/sunnahsource-hadith-api-docs.md.
        const string reply = """
            {
              "success": true, "section": "hadith", "lang": "en",
              "data": {
                "book": "nawawi40", "book_title": "40 Hadith Nawawi", "lang": "en", "page": 1, "limit": 1, "total": 3,
                "hadiths": [{ "book": "nawawi40", "hadith_number": "2", "arabic": "…", "english": "Be kind.", "narrator": "Umar", "sunnah_ref": "40 Hadith Nawawi 2" }]
              }
            }
            """;
        var http = new FakeHttp((HttpStatusCode.OK, reply), (HttpStatusCode.OK, reply));
        var settings = new AppSettings { SunnahSource = { Collections = { ["nawawi40"] = "40 Hadith Nawawi" } } };

        var result = await new SunnahSourceHadithProvider(http.Client, Options.Create(settings)).GetRandomAsync(CancellationToken.None);

        result.Value.Text.Should().Be("Be kind.");
        result.Value.Narrator.Should().Be("Umar");
        result.Value.Citation.Key.Should().Be("nawawi40:2");
        http.Urls[0].Should().Be("https://api.test/v1/hadith.php?lang=en&book=nawawi40&limit=1&page=1");
        http.Urls[1].Should().MatchRegex(@"&page=[1-3]$");
    }

    [Fact]
    public async Task A_refused_key_is_a_failure_not_an_unsuitable_hadith()
    {
        var http = new FakeHttp((HttpStatusCode.Unauthorized, """{"success":false,"error":"Invalid or disabled API key."}"""));

        var result = await new SunnahSourceHadithProvider(http.Client, Options.Create(new AppSettings { SunnahSource = Settings })).GetRandomAsync(CancellationToken.None);

        result.Error.Type.Should().Be(ErrorType.Failure);
        result.Error.Message.Should().Contain("Invalid or disabled API key.");
    }

    [Fact]
    public void Maps_english_text_narrator_citation_and_strips_html()
    {
        var hadith = MapOne("<p>Narrated Abu Huraira:</p> <p>The Prophet (&#65018;) said, &quot;Make things easy.&quot;</p>", narrator: "Abu Huraira").Value;

        hadith.Narrator.Should().Be("Narrated Abu Huraira:");
        hadith.Text.Should().Be("The Prophet (\uFDFA) said, \"Make things easy.\"");
        hadith.Citation.Display.Should().Be("Riyad as-Salihin 27");
        hadith.Citation.SourceUrl.Should().Be("https://sunnah.com/riyadussalihin:27");
    }

    [Fact]
    public void Keeps_the_whole_text_when_there_is_no_narrator() =>
        MapOne("Be kind: kindness adorns everything.").Value.Narrator.Should().BeEmpty();

    [Fact]
    public void A_hadith_from_another_collection_is_refused() =>
        MapOne("Some text.", book: "bukhari").IsFailure.Should().BeTrue();

    [Fact]
    public void A_narrator_line_too_long_for_a_slide_means_try_another() =>
        MapOne("Some text.", narrator: new string('x', 161)).Error.Type.Should().Be(ErrorType.Validation);

    [Theory]
    [InlineData("Sahih (Al-Albani)", true)]
    [InlineData("Hasan", true)]
    [InlineData("Da'if (Al-Albani)", false)]
    public void Filters_by_grade_when_one_is_given(string grade, bool accepted) =>
        MapOne("Some text.", grade: grade).IsSuccess.Should().Be(accepted);

    private static Result<Sunnah.Domain.Carousels.ValueObjects.Hadith> MapOne(
        string english, string? narrator = null, string? grade = null, string book = "riyadussalihin") =>
        Map("riyadussalihin", new HadithDto(book, "27", english, narrator, grade), Settings);
}
