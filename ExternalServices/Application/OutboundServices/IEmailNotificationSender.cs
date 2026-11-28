using foll_notifications.ExternalServices.Domain.Model;

namespace foll_notifications.ExternalServices.Application.OutboundServices;

public interface IEmailNotificationSender
{
    Task<EmailNotificationResult> SendAsync(EmailNotificationRequest request, CancellationToken cancellationToken = default);
}
