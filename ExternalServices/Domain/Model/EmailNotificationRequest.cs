namespace foll_notifications.ExternalServices.Domain.Model;

public record EmailNotificationRequest(string Email, string Name, string Subject, string Text);
public record EmailNotificationResult(bool Success, string? ProviderMessageId, string? ErrorMessage);
