using System.Net;
using System.Text;
using System.Text.Json;
using foll_notifications.ExternalServices.Domain.Model;
using foll_notifications.ExternalServices.Infrastructure.Configuration;
using foll_notifications.ExternalServices.Infrastructure.Sms;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Foll.Notifications.Tests;

public class InfobipSmsNotificationSenderTests
{
    [Fact]
    public async Task SendsAuthenticatedV3RequestAndPreservesProviderId()
    {
        var handler = new Stub(async request =>
        {
            Assert.Equal("https://test.api.infobip.com/sms/3/messages", request.RequestUri!.AbsoluteUri);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("App test-key", request.Headers.Authorization!.ToString());
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var message = json.RootElement.GetProperty("messages")[0];
            Assert.Equal("InfoSMS", message.GetProperty("sender").GetString());
            Assert.Equal("51999999999", message.GetProperty("destinations")[0].GetProperty("to").GetString());
            Assert.Equal("Alerta de prueba", message.GetProperty("content").GetProperty("text").GetString());
            return Response(HttpStatusCode.OK, """{"messages":[{"messageId":"infobip-id","status":{"groupId":1}}]}""");
        });
        var result = await Sender(handler).SendAsync(new("+51999999999", "Alerta de prueba"));
        Assert.True(result.Success);
        Assert.Equal("infobip-id", result.ProviderMessageId);
    }

    [Theory]
    [InlineData(401, "{\"secret\":\"must-not-leak\"}")]
    [InlineData(429, "rate limited")]
    [InlineData(500, "provider failure")]
    [InlineData(200, "{\"messages\":[{\"messageId\":\"rejected\",\"status\":{\"groupId\":5}}]}")]
    [InlineData(200, "{\"messages\":[]}")]
    [InlineData(200, "{\"messages\":[{\"messageId\":\"missing-status\"}]}")]
    [InlineData(200, "invalid json")]
    public async Task DoesNotReportRejectedOrInvalidResponsesAsSent(int status, string body)
    {
        var result = await Sender(new Stub(_ => Task.FromResult(Response((HttpStatusCode)status, body))))
            .SendAsync(new("+51999999999", "test"));
        Assert.False(result.Success);
        Assert.Null(result.ProviderMessageId);
        Assert.DoesNotContain("must-not-leak", result.ErrorMessage!);
    }

    [Theory]
    [InlineData("", "https://test.api.infobip.com", "InfoSMS")]
    [InlineData("key", "", "InfoSMS")]
    [InlineData("key", "http://test.api.infobip.com", "InfoSMS")]
    [InlineData("key", "https://test.api.infobip.com/sms/3/messages", "InfoSMS")]
    [InlineData("key", "https://test.api.infobip.com", "")]
    public async Task MissingOrInvalidConfigurationDoesNotCallProvider(string key, string url, string sender)
    {
        var handler = new Stub(_ => throw new Xunit.Sdk.XunitException("Should not send"));
        var result = await Sender(handler, new() { ApiKey = key, BaseUrl = url, FromPhoneNumber = sender })
            .SendAsync(new("+51999999999", "test"));
        Assert.False(result.Success);
    }

    [Fact]
    public async Task NetworkFailureIsRecordedAsFailure()
    {
        var result = await Sender(new Stub(_ => throw new HttpRequestException("network")))
            .SendAsync(new("+51999999999", "test"));
        Assert.False(result.Success);
    }

    private static InfobipSmsNotificationSender Sender(HttpMessageHandler handler, SmsOptions? config = null) =>
        new(new HttpClient(handler), Options.Create(config ?? new SmsOptions {
            ApiKey = "test-key", BaseUrl = "https://test.api.infobip.com", FromPhoneNumber = "InfoSMS"
        }), NullLogger<InfobipSmsNotificationSender>.Instance);

    private static HttpResponseMessage Response(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Stub(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
    }
}
