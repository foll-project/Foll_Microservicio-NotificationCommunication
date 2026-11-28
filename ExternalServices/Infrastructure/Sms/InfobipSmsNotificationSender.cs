using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using foll_notifications.ExternalServices.Application.OutboundServices;
using foll_notifications.ExternalServices.Domain.Model;
using foll_notifications.ExternalServices.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace foll_notifications.ExternalServices.Infrastructure.Sms;

public class InfobipSmsNotificationSender(
    HttpClient client,
    IOptions<SmsOptions> options,
    ILogger<InfobipSmsNotificationSender> logger) : ISmsNotificationSender
{
    public async Task<SmsNotificationResult> SendAsync(SmsNotificationRequest request, CancellationToken cancellationToken = default)
    {
        var config = options.Value;
        if (string.IsNullOrWhiteSpace(config.ApiKey))
            return SmsNotificationResult.Failed("Infobip: Sms:ApiKey no esta configurado.");
        if (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out var baseUrl) ||
            baseUrl.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(baseUrl.UserInfo) ||
            baseUrl.AbsolutePath != "/" || !string.IsNullOrEmpty(baseUrl.Query) || !string.IsNullOrEmpty(baseUrl.Fragment))
            return SmsNotificationResult.Failed("Infobip: Sms:BaseUrl debe ser la URL HTTPS base de tu cuenta, sin ruta.");
        if (string.IsNullOrWhiteSpace(config.FromPhoneNumber))
            return SmsNotificationResult.Failed("Infobip: Sms:FromPhoneNumber (remitente) no esta configurado.");
        var destination = request.PhoneNumber?.Trim().TrimStart('+');
        if (string.IsNullOrWhiteSpace(destination) || destination.Length is < 7 or > 15 ||
            destination[0] == '0' || destination.Any(c => c is < '0' or > '9'))
            return SmsNotificationResult.Failed("Infobip: el numero destino debe estar en formato internacional.");
        if (string.IsNullOrWhiteSpace(request.Message))
            return SmsNotificationResult.Failed("Infobip: el mensaje SMS es obligatorio.");

        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl, "sms/3/messages"));
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("App", config.ApiKey.Trim());
            httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            httpRequest.Content = JsonContent.Create(new
            {
                messages = new[] { new {
                    sender = config.FromPhoneNumber.Trim(),
                    destinations = new[] { new { to = destination } },
                    content = new { text = request.Message }
                } }
            });
            using var response = await client.SendAsync(httpRequest, cancellationToken);
            // Do not persist raw provider bodies: they may contain personal data.
            if (!response.IsSuccessStatusCode)
                return SmsNotificationResult.Failed($"Infobip: HTTP {(int)response.StatusCode}. Revisa credenciales, permisos SMS, saldo y destinatario en el portal.");

            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            if (!body.RootElement.TryGetProperty("messages", out var messages) ||
                messages.ValueKind != JsonValueKind.Array || messages.GetArrayLength() != 1)
                return SmsNotificationResult.Failed("Infobip: respuesta sin el resultado del SMS.");
            var message = messages[0];
            if (!message.TryGetProperty("messageId", out var id) || id.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(id.GetString()) || !message.TryGetProperty("status", out var status) ||
                status.ValueKind != JsonValueKind.Object || !status.TryGetProperty("groupId", out var group) ||
                !group.TryGetInt32(out var groupId))
                return SmsNotificationResult.Failed("Infobip: respuesta sin identificador o estado valido.");
            // PENDING (1) or DELIVERED (3). HTTP 200 alone does not imply acceptance.
            if (groupId is not (1 or 3))
                return SmsNotificationResult.Failed($"Infobip: SMS no aceptado (grupo {groupId}). Consulta el portal para el detalle.");

            logger.LogInformation("Infobip SMS aceptado | ProviderMessageId={ProviderMessageId} | StatusGroup={StatusGroup}", id.GetString(), groupId);
            return SmsNotificationResult.Sent(id.GetString());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or FormatException)
        {
            logger.LogWarning("Infobip SMS fallo | ErrorType={ErrorType}", exception.GetType().Name);
            return SmsNotificationResult.Failed($"Infobip: no se pudo completar el envio ({exception.GetType().Name}).");
        }
    }
}
