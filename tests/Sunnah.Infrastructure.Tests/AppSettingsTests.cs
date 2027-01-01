using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Infrastructure.Tests;

public class AppSettingsTests
{
    // Same shape as the user-secrets JSON in the README.
    private const string Secrets = """
        {
          "Postgres": { "ConnectionString": "Host=db" },
          "SunnahSource": { "ApiKey": "s" },
          "Gemini": { "ApiKey": "g" },
          "R2": { "AccountId": "a", "AccessKeyId": "k", "SecretAccessKey": "x", "Bucket": "b" },
          "Telegram": { "BotToken": "t", "ApproverUserId": 42 },
          "Buffer": { "AccessToken": "t", "OrganizationId": "o", "ChannelId": "c" },
          "Auth0": { "Domain": "tenant.eu.auth0.com", "ClientId": "i" }
        }
        """;

    [Fact]
    public void The_real_appsettings_file_plus_the_secrets_is_a_complete_configuration()
    {
        var settings = Load(Secrets);

        settings.Postgres.ConnectionString.Should().Be("Host=db");
        settings.Telegram.ApproverUserId.Should().Be(42);
        settings.R2.Bucket.Should().Be("b");
        settings.Buffer.Mode.Should().Be("addToQueue");
        settings.SunnahSource.BaseUrl.Should().Be("https://sunnahsource.org/islamicapis/api/v1/");
        settings.SunnahSource.Collections.Should().HaveCount(18).And.Contain("abudawud", "Sunan Abi Dawud");
    }

    [Fact]
    public void Names_every_missing_key()
    {
        var load = () => Load("""{ "Postgres": { "ConnectionString": "Host=db" }, "Gemini": { "ApiKey": "" } }""");

        var message = load.Should().Throw<OptionsValidationException>().Which.Message;
        message.Should().ContainAll(
            "'AppSettings.SunnahSource' members: 'ApiKey'",
            "'AppSettings.Gemini' members: 'ApiKey'",
            "'AppSettings.R2' members: 'AccountId'",
            "'AppSettings.R2' members: 'AccessKeyId'",
            "'AppSettings.R2' members: 'SecretAccessKey'",
            "'AppSettings.R2' members: 'Bucket'",
            "'AppSettings.Telegram' members: 'BotToken'",
            "'AppSettings.Telegram' members: 'ApproverUserId'",
            "'AppSettings.Buffer' members: 'AccessToken'",
            "'AppSettings.Buffer' members: 'OrganizationId'",
            "'AppSettings.Buffer' members: 'ChannelId'",
            "'AppSettings.Auth0' members: 'Domain'",
            "'AppSettings.Auth0' members: 'ClientId'");
    }

    [Theory]
    [InlineData("https://tenant.eu.auth0.com")]
    [InlineData("tenant.eu.auth0.com/")]
    public void The_auth0_domain_must_be_a_bare_host_name(string domain)
    {
        var load = () => Load(Secrets.Replace("tenant.eu.auth0.com", domain));

        load.Should().Throw<OptionsValidationException>().WithMessage("*without https://*");
    }

    [Fact]
    public void A_missing_connection_string_says_where_to_put_it()
    {
        var load = () => Load("{}");

        load.Should().Throw<InvalidOperationException>().WithMessage("Postgres:ConnectionString is missing*");
    }

    [Fact]
    public async Task A_used_up_quota_is_reported_at_once_with_the_vendors_reason()
    {
        var gemini = new FakeHttp((HttpStatusCode.TooManyRequests, "You exceeded your current quota"));
        await using var provider = Services(Secrets)
            .AddLogging()
            .ConfigureAll<HttpClientFactoryOptions>(o => o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = gemini))
            .BuildServiceProvider();

        var image = await provider.GetRequiredService<IImageGenerator>()
            .GenerateAsync("a lamp", StyleProfile.Create("test", 1, "{scene}", "").Value, CancellationToken.None);

        image.Error.Message.Should().Be("Gemini returned 429: You exceeded your current quota");
        gemini.Urls.Should().ContainSingle();
    }

    [Fact]
    public void Jobs_stay_off_unless_the_mode_is_production()
    {
        new AppSettings().AppMode.Should().Be(AppMode.Development);
        Load(Secrets.Replace("\"Postgres\"", "\"AppMode\": \"Production\", \"Postgres\"")).AppMode.Should().Be(AppMode.Production);
    }

    [Fact]
    public void Registering_the_services_does_not_start_a_job_server() =>
        Services(Secrets).Count(s => s.ServiceType == typeof(IHostedService)).Should().Be(1, "only the Telegram poller runs by default");

    private static AppSettings Load(string json)
    {
        using var provider = Services(json).BuildServiceProvider();
        return provider.GetRequiredService<IOptions<AppSettings>>().Value;
    }

    private static IServiceCollection Services(string json)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build();
        return new ServiceCollection().AddInfrastructure(configuration);
    }
}
