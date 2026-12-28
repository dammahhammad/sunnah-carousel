using Sunnah.Application.Carousels;
using Sunnah.Infrastructure.Telegram;

namespace Sunnah.Infrastructure.Tests;

public class TelegramUpdateMapperTests
{
    private const long Approver = 42;
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Button_tap_from_the_approver_becomes_a_button_command()
    {
        var update = new TgUpdate(7, null, new TgCallbackQuery("cb", new TgUser(Approver), new TgMessage(100, null, 0, "preview", null), "A:x:1"));

        var command = TelegramUpdateMapper.Map(update, Approver, Now);

        command.Should().NotBeNull();
        command!.Kind.Should().Be(ReplyKind.Button);
        command.ProviderMessageId.Should().Be("7");
        command.ButtonPayload.Should().Be("A:x:1");
        command.ContextMessageId.Should().Be("100");
    }

    [Fact]
    public void Text_reply_carries_the_message_it_replies_to()
    {
        var reply = new TgMessage(201, new TgUser(Approver), 1_766_642_400, "Softer hook please", new TgMessage(100, null, 0, null, null));

        var command = TelegramUpdateMapper.Map(new TgUpdate(8, reply, null), Approver, Now);

        command!.Kind.Should().Be(ReplyKind.Text);
        command.Text.Should().Be("Softer hook please");
        command.ContextMessageId.Should().Be("100");
        command.ReceivedAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1_766_642_400));
    }

    [Fact]
    public void Anyone_else_is_ignored()
    {
        var stranger = new TgUpdate(9, new TgMessage(300, new TgUser(999), 0, "approve", null), null);
        var strangerTap = new TgUpdate(10, null, new TgCallbackQuery("cb", new TgUser(999), null, "A:x:1"));

        TelegramUpdateMapper.Map(stranger, Approver, Now).Should().BeNull();
        TelegramUpdateMapper.Map(strangerTap, Approver, Now).Should().BeNull();
    }

    [Fact]
    public void Updates_deserialise_from_Telegram_json()
    {
        const string json = """
            {"ok":true,"result":[{"update_id":5,"callback_query":{"id":"abc","from":{"id":42},"message":{"message_id":100,"date":1},"data":"R:x:2"}}]}
            """;

        var response = System.Text.Json.JsonSerializer.Deserialize<TgResponse<TgUpdate[]>>(json, HttpHelper.SnakeCase);

        response!.Result![0].CallbackQuery!.Data.Should().Be("R:x:2");
        response.Result[0].CallbackQuery!.Message!.MessageId.Should().Be(100);
    }
}
