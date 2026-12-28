using Sunnah.Application.Abstractions;
using Sunnah.Infrastructure.Buffer;

namespace Sunnah.Infrastructure.Tests;

public class BufferSocialPublisherTests
{
    [Fact]
    public void Success_returns_the_post_id() =>
        BufferSocialPublisher.ReadCreatePostResult("""{"data":{"createPost":{"__typename":"PostActionSuccess","post":{"id":"p1"}}}}""")
            .Value.Should().Be("p1");

    [Fact]
    public void A_mutation_error_means_the_post_was_not_created() =>
        BufferSocialPublisher.ReadCreatePostResult("""{"data":{"createPost":{"__typename":"InvalidInputError","message":"bad channel"}}}""")
            .Error.Should().Match<Sunnah.Domain.Common.Error>(e => e.Code == PublishErrors.NotCreatedCode && e.Message.Contains("bad channel"));

    [Fact]
    public void Top_level_errors_mean_the_post_was_not_created() =>
        BufferSocialPublisher.ReadCreatePostResult("""{"errors":[{"message":"Unauthorized"}]}""")
            .Error.Code.Should().Be(PublishErrors.NotCreatedCode);

    [Fact]
    public void An_unreadable_answer_is_treated_as_unknown() =>
        BufferSocialPublisher.ReadCreatePostResult("<html>gateway timeout</html>")
            .Error.Code.Should().Be(PublishErrors.OutcomeUnknownCode);
}
