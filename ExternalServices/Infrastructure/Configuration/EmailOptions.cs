namespace foll_notifications.ExternalServices.Infrastructure.Configuration;

public class EmailOptions
{
    public string Provider { get; set; } = "Disabled";
    public string? ApiKey { get; set; }
    public string? SenderEmail { get; set; }
    public string SenderName { get; set; } = "Foll";
}
