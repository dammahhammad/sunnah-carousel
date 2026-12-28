using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Sunnah.Infrastructure.Telegram;

namespace Sunnah.Infrastructure.Tests;

public class TelegramApiTests
{
    [Fact]
    public async Task Calls_the_right_address_even_though_tokens_contain_a_colon()
    {
        var telegram = new FakeTelegram();
        var settings = new AppSettings { Telegram = { BaseUrl = "https://api.telegram.org/", BotToken = "123456:ABC-def" } };

        var sent = await new TelegramApi(telegram, Options.Create(settings)).SendMessageAsync(42, "Hello", null, CancellationToken.None);

        sent.Value.MessageId.Should().Be(7);
        telegram.Url.Should().Be("https://api.telegram.org/bot123456:ABC-def/sendMessage");
        telegram.Body.Should().Be("""{"chat_id":42,"text":"Hello"}""");
    }

    private sealed class FakeTelegram : HttpMessageHandler, IHttpClientFactory
    {
        public string? Url { get; private set; }
        public string? Body { get; private set; }

        public HttpClient CreateClient(string name) => new(this);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri!.AbsoluteUri;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"ok":true,"result":{"message_id":7,"date":0}}""", Encoding.UTF8, "application/json"),
            };
        }
    }
}
