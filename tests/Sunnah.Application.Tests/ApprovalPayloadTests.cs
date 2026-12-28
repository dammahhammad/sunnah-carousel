using System.Text;
using Sunnah.Application.Carousels;

namespace Sunnah.Application.Tests;

public class ApprovalPayloadTests
{
    [Fact]
    public void Round_trips_and_fits_Telegram_callback_limit()
    {
        var payload = new ApprovalPayload(ApprovalAction.Reject, Guid.NewGuid(), 123);

        var text = payload.Format();

        Encoding.UTF8.GetByteCount(text).Should().BeLessThanOrEqualTo(ApprovalPayload.MaxBytes);
        ApprovalPayload.TryParse(text, out var parsed).Should().BeTrue();
        parsed.Should().Be(payload);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("X:00000000000000000000000000000000:1")]
    [InlineData("A:not-a-guid:1")]
    [InlineData("A:00000000000000000000000000000000:-1")]
    public void Rejects_anything_else(string? value) => ApprovalPayload.TryParse(value, out _).Should().BeFalse();
}
