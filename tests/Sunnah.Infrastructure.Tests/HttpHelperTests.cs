using System.Net;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Tests;

public class HttpHelperTests
{
    private sealed record Reply(string? FirstName);

    [Fact]
    public async Task Reads_a_successful_reply() =>
        (await Get(new FakeHttp((HttpStatusCode.OK, """{ "first_name": "Ali" }""")))).Value.FirstName.Should().Be("Ali");

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"Invalid key"}""", "Vendor returned 401: {\"error\":\"Invalid key\"}")]
    [InlineData(HttpStatusCode.Accepted, """{ "first_name": "Ali" }""", "Vendor is still processing the request.")]
    [InlineData(HttpStatusCode.OK, "null", "Vendor sent an empty reply.")]
    public async Task Says_what_went_wrong(HttpStatusCode status, string body, string message) =>
        (await Get(new FakeHttp((status, body)))).Error.Message.Should().Be(message);

    [Fact]
    public async Task A_reply_that_is_not_json_is_an_error() =>
        (await Get(new FakeHttp((HttpStatusCode.OK, "<html>")))).Error.Code.Should().Be("Api.Unreadable");

    [Fact]
    public async Task A_network_failure_is_an_error_without_the_address()
    {
        var result = await Get(new FakeHttp());

        result.Error.Message.Should().Be("Vendor couldn't be reached: no network");
    }

    private static Task<Result<Reply>> Get(FakeHttp http) =>
        http.Client.GetAsync<Reply>("Vendor", "secret/path", HttpHelper.SnakeCase, CancellationToken.None);
}
