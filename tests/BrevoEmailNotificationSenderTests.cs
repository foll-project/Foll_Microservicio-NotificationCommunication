using System.Net;
using System.Text;
using System.Text.Json;
using foll_notifications.ExternalServices.Domain.Model;
using foll_notifications.ExternalServices.Infrastructure.Configuration;
using foll_notifications.ExternalServices.Infrastructure.Email;
using Microsoft.Extensions.Options;
using Xunit;

namespace Foll.Notifications.Tests;

public class BrevoEmailNotificationSenderTests
{
    [Fact]
    public async Task SendsTransactionalEmailToCaregiverWithApiKey()
    {
        using var client = HttpAndGatewayTests.Client(request => {
            Assert.Equal("https://api.brevo.com/v3/smtp/email", request.RequestUri!.AbsoluteUri);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("test-key", request.Headers.GetValues("api-key").Single());
            using var json = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            Assert.Equal("foll@example.com", json.RootElement.GetProperty("sender").GetProperty("email").GetString());
            Assert.Equal("ana@gmail.com", json.RootElement.GetProperty("to")[0].GetProperty("email").GetString());
            Assert.Equal("Caida", json.RootElement.GetProperty("subject").GetString());
            Assert.Equal("Alerta y ubicacion", json.RootElement.GetProperty("textContent").GetString());
            return new(HttpStatusCode.Created) { Content = new StringContent("""{"messageId":"brevo-id"}""", Encoding.UTF8, "application/json") };
        });
        var result = await new BrevoEmailNotificationSender(client, Options.Create(Config())).SendAsync(Request());
        Assert.True(result.Success);
        Assert.Equal("brevo-id", result.ProviderMessageId);
    }

    [Theory]
    [InlineData(401, "secret-must-not-leak")]
    [InlineData(400, "invalid sender")]
    [InlineData(429, "quota")]
    [InlineData(500, "provider failure")]
    [InlineData(201, "{}")]
    [InlineData(201, "invalid json")]
    public async Task ProviderErrorsAreFailuresWithoutLeakingBody(int code, string body)
    {
        using var client = HttpAndGatewayTests.Client(_ => new((HttpStatusCode)code) { Content = new StringContent(body) });
        var result = await new BrevoEmailNotificationSender(client, Options.Create(Config())).SendAsync(Request());
        Assert.False(result.Success);
        Assert.Null(result.ProviderMessageId);
        Assert.DoesNotContain("secret-must-not-leak", result.ErrorMessage!);
    }

    [Theory]
    [InlineData("", "foll@example.com", "ana@gmail.com")]
    [InlineData("key", "", "ana@gmail.com")]
    [InlineData("key", "invalid", "ana@gmail.com")]
    [InlineData("key", "foll@example.com", "invalid")]
    public async Task InvalidConfigurationOrRecipientDoesNotCallProvider(string key, string from, string to)
    {
        using var client = HttpAndGatewayTests.Client(_ => throw new Xunit.Sdk.XunitException("No network expected"));
        var config = Config(); config.ApiKey = key; config.SenderEmail = from;
        var result = await new BrevoEmailNotificationSender(client, Options.Create(config)).SendAsync(Request() with { Email = to });
        Assert.False(result.Success);
    }

    [Fact]
    public async Task NetworkFailureDoesNotEscape()
    {
        using var client = HttpAndGatewayTests.Client(_ => throw new HttpRequestException("offline"));
        Assert.False((await new BrevoEmailNotificationSender(client, Options.Create(Config())).SendAsync(Request())).Success);
    }

    private static EmailOptions Config() => new() { Provider = "Brevo", ApiKey = "test-key", SenderEmail = "foll@example.com" };
    private static EmailNotificationRequest Request() => new("ana@gmail.com", "Ana", "Caida", "Alerta y ubicacion");
}
