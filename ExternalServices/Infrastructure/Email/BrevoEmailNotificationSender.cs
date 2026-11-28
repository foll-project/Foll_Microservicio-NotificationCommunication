using System.Net.Mail;
using System.Net.Http.Json;
using System.Text.Json;
using foll_notifications.ExternalServices.Application.OutboundServices;
using foll_notifications.ExternalServices.Domain.Model;
using foll_notifications.ExternalServices.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace foll_notifications.ExternalServices.Infrastructure.Email;

public class BrevoEmailNotificationSender(HttpClient client, IOptions<EmailOptions> options) : IEmailNotificationSender
{
    public async Task<EmailNotificationResult> SendAsync(EmailNotificationRequest request, CancellationToken cancellationToken = default)
    {
        var config = options.Value;
        if (string.IsNullOrWhiteSpace(config.ApiKey)) return Failed("Brevo: Email:ApiKey no esta configurado.");
        if (!IsValidEmail(config.SenderEmail)) return Failed("Brevo: Email:SenderEmail debe ser un remitente verificado valido.");
        if (!IsValidEmail(request.Email)) return Failed("Brevo: correo destinatario invalido.");
        if (string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.Text))
            return Failed("Brevo: asunto y contenido son obligatorios.");
        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
            httpRequest.Headers.Add("api-key", config.ApiKey!.Trim());
            httpRequest.Content = JsonContent.Create(new {
                sender = new { email = config.SenderEmail!.Trim(), name = config.SenderName },
                to = new[] { new { email = request.Email.Trim(), name = request.Name } },
                subject = request.Subject,
                textContent = request.Text
            });
            using var response = await client.SendAsync(httpRequest, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return Failed($"Brevo: HTTP {(int)response.StatusCode}. Revisa API key, remitente verificado y activacion de correos transaccionales.");
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            if (!json.RootElement.TryGetProperty("messageId", out var id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
                return Failed("Brevo: respuesta sin messageId valido.");
            return new(true, id.GetString(), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or FormatException)
        {
            return Failed($"Brevo: no se pudo completar el envio ({ex.GetType().Name}).");
        }
    }

    public static bool IsValidEmail(string? value) => !string.IsNullOrWhiteSpace(value) &&
        MailAddress.TryCreate(value.Trim(), out var address) && address.Address == value.Trim();
    private static EmailNotificationResult Failed(string error) => new(false, null, error);
}
