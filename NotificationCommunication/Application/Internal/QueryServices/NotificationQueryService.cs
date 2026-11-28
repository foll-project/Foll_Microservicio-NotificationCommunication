using foll_notifications.NotificationCommunication.Domain.Model.Entities;
using foll_notifications.NotificationCommunication.Domain.Model.Queries;
using foll_notifications.NotificationCommunication.Domain.Repositories;
using foll_notifications.NotificationCommunication.Domain.Services;

namespace foll_notifications.NotificationCommunication.Application.Internal.QueryServices;

public class NotificationQueryService : INotificationQueryService
{
    private readonly INotificationLogRepository _notificationLogRepository;

    public NotificationQueryService(INotificationLogRepository notificationLogRepository)
    {
        _notificationLogRepository = notificationLogRepository;
    }

    public async Task<IReadOnlyCollection<NotificationLog>> Handle(ListNotificationsForUserQuery query)
    {
        var logs = await _notificationLogRepository.ListByUserIdAsync(query.UserId);
        return logs.Where(log => log.NotificationChannel != foll_notifications.NotificationCommunication.Domain.Model.Enums.NotificationChannel.Email).ToArray();
    }

    public async Task<NotificationLog?> Handle(GetNotificationByIdQuery query)
    {
        return await _notificationLogRepository.FindByIdAndUserIdAsync(query.NotificationLogId, query.UserId);
    }

    public async Task<NotificationLog?> Handle(GetNotificationDeliveryStatusQuery query)
    {
        return await _notificationLogRepository.FindByIdAndUserIdAsync(query.NotificationLogId, query.UserId);
    }
}
