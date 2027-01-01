using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels.ValueObjects;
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

    [Fact]
    public async Task A_hadith_is_sent_word_for_word_with_its_source_and_two_buttons()
    {
        var telegram = new FakeTelegram();
        var options = Options.Create(new AppSettings { Telegram = { BaseUrl = "https://api.telegram.org/", BotToken = "1:a", ApproverUserId = 42 } });
        var channel = new TelegramApprovalChannel(
            new TelegramApi(telegram, options), options, NullLogger<TelegramApprovalChannel>.Instance);
        var citation = HadithCitation.Create("muslim", "Sahih Muslim", "2564", null, "Sahih", "https://sunnah.com/muslim:2564").Value;
        var hadith = Hadith.Create(citation, "Narrated Abu Huraira:", "Do not envy one another.").Value;
        var draftId = Guid.NewGuid();

        var sent = await channel.SendHadithForApprovalAsync(new HadithApprovalRequest(draftId, 2, hadith, 4), CancellationToken.None);

        sent.Value.Should().Be("7");
        var body = JsonDocument.Parse(telegram.Body!).RootElement;
        body.GetProperty("text").GetString().Should().ContainAll(
            "Sahih Muslim 2564", "Sahih", "24 characters", "4 slides", "Narrated Abu Huraira:", "Do not envy one another.", "https://sunnah.com/muslim:2564");
        body.GetProperty("reply_markup").GetProperty("inline_keyboard")[0].EnumerateArray()
            .Select(b => b.GetProperty("callback_data").GetString())
            .Should().Equal($"H:{draftId:N}:2", $"N:{draftId:N}:2");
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
