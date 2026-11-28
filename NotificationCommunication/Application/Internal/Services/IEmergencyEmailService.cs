using foll_notifications.NotificationCommunication.Application.OutboundServices;
using foll_notifications.NotificationCommunication.Domain.Model.Commands;

namespace foll_notifications.NotificationCommunication.Application.Internal.Services;

public interface IEmergencyEmailService
{
    Task SendAsync(CreateNotificationFromEventCommand command, Guid incidentKey, IReadOnlyCollection<PatientPushRecipientDto> recipients);
}
