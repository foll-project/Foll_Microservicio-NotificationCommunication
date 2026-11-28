using System.Text.Json;
using foll_notifications.ExternalServices.Application.OutboundServices;
using foll_notifications.ExternalServices.Domain.Model;
using foll_notifications.ExternalServices.Infrastructure.Configuration;
using foll_notifications.NotificationCommunication.Application.OutboundServices;
using foll_notifications.NotificationCommunication.Domain.Model.Commands;
using foll_notifications.NotificationCommunication.Domain.Model.Entities;
using foll_notifications.NotificationCommunication.Domain.Model.Enums;
using foll_notifications.NotificationCommunication.Domain.Repositories;
using foll_notifications.Shared.Domain.Repositories;
using Microsoft.Extensions.Options;

namespace foll_notifications.NotificationCommunication.Application.Internal.Services;

public class EmergencyEmailService(IEmailNotificationSender sender, IOptions<EmailOptions> options,
    INotificationLogRepository logs, IEmergencyLocationLinkService links, IUnitOfWork unit,
    ILogger<EmergencyEmailService> logger) : IEmergencyEmailService
{
    public async Task SendAsync(CreateNotificationFromEventCommand command, Guid incidentKey, IReadOnlyCollection<PatientPushRecipientDto> recipients)
    {
        if (!options.Value.Provider.Equals("Brevo", StringComparison.OrdinalIgnoreCase) || command.NotificationType != NotificationType.FallDetected)
            return;
        var handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var recipient in recipients)
        {
            if (string.IsNullOrWhiteSpace(recipient.Email) || !handled.Add(recipient.Email.Trim())) continue;
            try
            {
                // Delivery records are separate from the push records shown in the app.
                var existing = await logs.ListByUserIdAsync(recipient.UserId);
                if (existing.Any(log => log.NotificationChannel == NotificationChannel.Email && HasIncident(log.DataJson, incidentKey))) continue;
                var link = await links.CreateLinkAsync(incidentKey, command.PatientId, command.DeviceId, DateTime.UtcNow);
                var body = $"{command.Body}\n\nUbicacion temporal: {link.Url}";
                var log = new NotificationLog(recipient.UserId, command.NotificationType, NotificationChannel.Email,
                    command.Title, command.Body, JsonSerializer.Serialize(new { incidentKey = incidentKey.ToString(), email = recipient.Email.Trim() }),
                    command.DeviceEventId, command.PatientId, command.DeviceId, DateTime.UtcNow);
                await logs.AddAsync(log);
                // Persist intent before calling provider; do not retry ambiguous sends automatically.
                await unit.CompleteAsync();
                try
                {
                    var result = await sender.SendAsync(new EmailNotificationRequest(recipient.Email, recipient.FullName, command.Title, body));
                    if (result.Success) log.MarkSent(result.ProviderMessageId, DateTime.UtcNow);
                    else log.MarkFailed(result.ErrorMessage ?? "Brevo: error enviando correo.", DateTime.UtcNow);
                }
                catch (Exception ex)
                {
                    log.MarkFailed($"Brevo: fallo de envio ({ex.GetType().Name}).", DateTime.UtcNow);
                }
                logs.Update(log);
                await unit.CompleteAsync();
                logger.LogInformation("Correo de emergencia | UserId={UserId} | Status={Status} | ProviderMessageId={ProviderMessageId}",
                    recipient.UserId, log.NotificationStatus, log.ProviderMessageId);
            }
            catch (Exception ex)
            {
                // Push/SMS and realtime have already completed; email must not replay those effects.
                logger.LogWarning("No se pudo registrar correo de emergencia | UserId={UserId} | ErrorType={ErrorType}", recipient.UserId, ex.GetType().Name);
            }
        }
    }

    private static bool HasIncident(string? data, Guid key)
    {
        try { using var json = JsonDocument.Parse(data ?? "{}"); return json.RootElement.TryGetProperty("incidentKey", out var id) && id.GetString() == key.ToString(); }
        catch (JsonException) { return false; }
    }
}
