using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Infrastructure.Compositing;

namespace Sunnah.Infrastructure.Tests;

public class SlideTemplateTests
{
    [Fact]
    public void Text_is_html_encoded_and_every_placeholder_is_filled()
    {
        var model = new SlideRenderModel(
            SlideRole.Hadith, 1, 4, "Narrated <b>Umar</b>:", "He said, \"Fear Allah\" & be kind.", null, new Uri("https://r2.example/bg.png?sig=a&b=c"));

        var html = PlaywrightSlideCompositor.RenderHtml(model);

        html.Should().Contain("Narrated &lt;b&gt;Umar&lt;/b&gt;:");
        html.Should().Contain("He said, &quot;Fear Allah&quot; &amp; be kind.");
        html.Should().Contain("class=\"role-hadith\"");
        html.Should().Contain("2 / 4");
        html.Should().NotContain("{{");
    }
}
