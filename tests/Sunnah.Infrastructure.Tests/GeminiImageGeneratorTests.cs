using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;
using Sunnah.Infrastructure.Gemini;

namespace Sunnah.Infrastructure.Tests;

public class GeminiImageGeneratorTests
{
    [Fact]
    public async Task Sends_the_documented_request()
    {
        var gemini = new FakeGemini("""{ "status": "completed", "steps": [] }""");

        await Generate(gemini);

        gemini.Url.Should().Be("https://gemini.test/v1beta/interactions");
        var body = JsonDocument.Parse(gemini.Body!).RootElement;
        body.GetProperty("model").GetString().Should().Be("gemini-3.1-flash-lite-image");
        body.GetProperty("store").GetBoolean().Should().BeTrue();
        body.GetProperty("input")[0].GetProperty("text").GetString().Should().Be("Gouache of a lamp Strictly no text, people.");
        var format = body.GetProperty("response_format");
        format.GetProperty("aspect_ratio").GetString().Should().Be("4:5");
        format.GetProperty("image_size").GetString().Should().Be("1K");
        format.GetProperty("mime_type").GetString().Should().Be("image/jpeg");
    }

    [Fact]
    public async Task Returns_the_finished_image_and_ignores_drafts()
    {
        var image = await Generate(new FakeGemini("""
            {
              "status": "completed",
              "steps": [
                { "type": "thought", "content": [{ "type": "image", "data": "AQ==", "mime_type": "image/png" }] },
                { "type": "model_output", "content": [{ "type": "text", "text": "Here" }, { "type": "image", "data": "AgM=", "mime_type": "image/jpeg" }] }
              ]
            }
            """));

        image.Value.Bytes.Should().Equal(2, 3);
        image.Value.ContentType.Should().Be("image/jpeg");
    }

    [Fact]
    public async Task No_image_is_an_error_that_gives_the_status() =>
        (await Generate(new FakeGemini("""{ "status": "incomplete" }"""))).Error.Message.Should().Contain("incomplete");

    private static Task<Result<ImageData>> Generate(FakeGemini gemini)
    {
        var http = new HttpClient(gemini) { BaseAddress = new Uri("https://gemini.test/v1beta/") };
        var style = StyleProfile.Create("test", 1, "Gouache of {scene}", "text, people").Value;
        return new GeminiImageGenerator(http, Options.Create(new AppSettings())).GenerateAsync("a lamp", style, CancellationToken.None);
    }

    private sealed class FakeGemini(string reply) : HttpMessageHandler
    {
        public string? Url { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri!.ToString();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }
}
