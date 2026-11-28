using System.Reflection;
using foll_notifications.ExternalServices.Application.OutboundServices;
using foll_notifications.NotificationCommunication.Application.Internal.CommandServices;
using foll_notifications.NotificationCommunication.Application.Internal.QueryServices;
using foll_notifications.NotificationCommunication.Application.Internal.Services;
using foll_notifications.NotificationCommunication.Application.OutboundServices;
using foll_notifications.NotificationCommunication.Domain.Model.Entities;
using foll_notifications.NotificationCommunication.Domain.Model.Enums;
using foll_notifications.NotificationCommunication.Domain.Repositories;
using foll_notifications.NotificationCommunication.Domain.Services;
using foll_notifications.NotificationCommunication.Interfaces.REST;
using foll_notifications.Shared.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Sprint.Bdd;

public sealed class ServiceFixture : ScenarioFixture
{
    private readonly Mock<INotificationLogRepository> _logs = new(MockBehavior.Strict);
    private readonly Mock<IUserPushTokenRepository> _tokens = new(MockBehavior.Strict);
    private readonly Mock<IUnitOfWork> _unit = new(MockBehavior.Strict);
    private NotificationLog _notification = null!;
    private UserPushToken _token = null!;
    private UserPushToken? _registered;
    private int _saves;
    protected override Assembly ControllerAssembly => typeof(NotificationsController).Assembly;

    protected override void Register(IServiceCollection services)
    {
        services.AddSingleton<INotificationQueryService>(new NotificationQueryService(_logs.Object));
        services.AddSingleton<IUserPushTokenQueryService>(new UserPushTokenQueryService(_tokens.Object));
        services.AddSingleton<IUserPushTokenCommandService>(new UserPushTokenCommandService(_tokens.Object, _unit.Object));
        // Strict outbound doubles make any unexpected provider/network operation fail.
        services.AddSingleton<INotificationCommandService>(new NotificationCommandService(
            _logs.Object, _tokens.Object,
            new Mock<IPatientNotificationAccessService>(MockBehavior.Strict).Object,
            new Mock<INotificationRealtimePublisher>(MockBehavior.Strict).Object,
            new Mock<IPushNotificationSender>(MockBehavior.Strict).Object,
            new Mock<ISmsNotificationSender>(MockBehavior.Strict).Object,
            new Mock<ISmsNotificationLogRepository>(MockBehavior.Strict).Object,
            new Mock<IEmergencyLocationLinkService>(MockBehavior.Strict).Object, _unit.Object,
            new Mock<IEmergencyEmailService>(MockBehavior.Strict).Object));
    }

    public override void Prepare(string operation, bool valid)
    {
        var owner = valid ? 7L : 99L;
        _notification = new NotificationLog(owner, NotificationType.FallDetected, NotificationChannel.Push,
            "Alerta", "Caida detectada", null, null, 25, 1001, DateTime.UtcNow);
        typeof(NotificationLog).GetProperty(nameof(NotificationLog.NotificationLogId))!.SetValue(_notification, 41L);
        _token = new UserPushToken(owner, "stored-token", PushPlatform.Web, "Browser", DateTime.UtcNow);
        typeof(UserPushToken).GetProperty(nameof(UserPushToken.UserPushTokenId))!.SetValue(_token, 42L);
        _logs.Setup(r => r.ListByUserIdAsync(7)).ReturnsAsync(() => _notification.UserId == 7 ? new[] { _notification } : Array.Empty<NotificationLog>());
        _logs.Setup(r => r.FindByIdAndUserIdAsync(41, 7)).ReturnsAsync(() => _notification.UserId == 7 ? _notification : null);
        _logs.Setup(r => r.Update(It.IsAny<NotificationLog>()));
        _tokens.Setup(r => r.ListByUserIdAsync(7)).ReturnsAsync(() => _token.UserId == 7 ? new[] { _token } : Array.Empty<UserPushToken>());
        _tokens.Setup(r => r.FindByIdAndUserIdAsync(42, 7)).ReturnsAsync(() => _token.UserId == 7 ? _token : null);
        _tokens.Setup(r => r.FindByUserIdAndTokenAsync(7, "new-token")).ReturnsAsync((UserPushToken?)null);
        _tokens.Setup(r => r.AddAsync(It.IsAny<UserPushToken>())).Callback<UserPushToken>(t =>
        {
            typeof(UserPushToken).GetProperty(nameof(UserPushToken.UserPushTokenId))!.SetValue(t, 43L);
            _registered = t;
        }).Returns(Task.CompletedTask);
        _tokens.Setup(r => r.Update(It.IsAny<UserPushToken>()));
        _unit.Setup(u => u.CompleteAsync()).Callback(() => _saves++).Returns(Task.CompletedTask);
        VerifyDependencies = () => Assert.Equal(0, _saves);
        switch (operation)
        {
            case "listar-notificaciones":
                Path = "/api/notifications"; Authenticate = valid;
                if (valid) Contract = json => { Assert.Equal(1, json.GetArrayLength()); AssertNotification(json[0]); };
                VerifyDependencies = () =>
                {
                    _logs.Verify(r => r.ListByUserIdAsync(7), valid ? Times.Once() : Times.Never());
                    Assert.Equal(0, _saves);
                };
                break;
            case "consultar-notificacion":
            case "estado-entrega":
                Path = "/api/notifications/41" + (operation == "estado-entrega" ? "/delivery-status" : "");
                if (valid) Contract = json =>
                {
                    Assert.Equal(41, json.GetProperty("notificationLogId").GetInt64());
                    Assert.Equal("Pending", json.GetProperty("notificationStatus").GetString());
                    if (operation == "consultar-notificacion") AssertNotification(json);
                };
                VerifyDependencies = () =>
                {
                    _logs.Verify(r => r.FindByIdAndUserIdAsync(41, 7), Times.Once());
                    Assert.Equal(0, _saves);
                };
                break;
            case "marcar-leida":
            case "confirmar-atencion":
                Method = HttpMethod.Post; Path = "/api/notifications/41/" + (operation == "marcar-leida" ? "read" : "acknowledge");
                VerifyDependencies = () =>
                {
                    _logs.Verify(r => r.FindByIdAndUserIdAsync(41, 7), Times.Once());
                    _logs.Verify(r => r.Update(_notification), valid ? Times.Once() : Times.Never());
                    Assert.Equal(valid ? 1 : 0, _saves);
                    Assert.Equal(valid ? (operation == "marcar-leida" ? NotificationStatus.Read : NotificationStatus.Acknowledged) : NotificationStatus.Pending,
                        _notification.NotificationStatus);
                    if (valid) Assert.NotNull(operation == "marcar-leida" ? _notification.ReadAt : _notification.AcknowledgedAt);
                    else { Assert.Null(_notification.ReadAt); Assert.Null(_notification.AcknowledgedAt); }
                };
                break;
            case "registrar-token":
                Method = HttpMethod.Post; Path = "/api/notifications/push-tokens";
                Body = new { token = valid ? "new-token" : "", platform = "Web", deviceName = "Browser", userId = 99 };
                if (valid) Contract = json => Assert.Equal(43, json.GetProperty("userPushTokenId").GetInt64());
                VerifyDependencies = () =>
                {
                    Assert.Equal(valid ? 1 : 0, _saves);
                    if (valid)
                    {
                        Assert.NotNull(_registered); Assert.Equal(7, _registered.UserId);
                        Assert.Equal("new-token", _registered.Token); Assert.True(_registered.IsActive);
                        Assert.Equal(PushPlatform.Web, _registered.Platform);
                    }
                    else Assert.Null(_registered);
                    _tokens.Verify(r => r.AddAsync(It.IsAny<UserPushToken>()), valid ? Times.Once() : Times.Never());
                };
                break;
            case "listar-tokens":
                Path = "/api/notifications/push-tokens"; Authenticate = valid;
                if (valid) Contract = json =>
                {
                    Assert.Equal(1, json.GetArrayLength());
                    Assert.Equal(7, json[0].GetProperty("userId").GetInt64());
                    Assert.Equal(42, json[0].GetProperty("userPushTokenId").GetInt64());
                    Assert.True(json[0].GetProperty("isActive").GetBoolean());
                };
                VerifyDependencies = () =>
                {
                    _tokens.Verify(r => r.ListByUserIdAsync(7), valid ? Times.Once() : Times.Never());
                    Assert.Equal(0, _saves);
                };
                break;
            case "desactivar-token":
                Method = HttpMethod.Delete; Path = "/api/notifications/push-tokens/42";
                VerifyDependencies = () =>
                {
                    _tokens.Verify(r => r.FindByIdAndUserIdAsync(42, 7), Times.Once());
                    _tokens.Verify(r => r.Update(_token), valid ? Times.Once() : Times.Never());
                    Assert.Equal(!valid, _token.IsActive);
                    Assert.Equal(valid ? 1 : 0, _saves);
                };
                break;
            default: throw new ArgumentOutOfRangeException(nameof(operation), operation, "Funcionalidad desconocida");
        }
    }

    private static void AssertNotification(System.Text.Json.JsonElement json)
    {
        Assert.Equal(41, json.GetProperty("notificationLogId").GetInt64());
        Assert.Equal(7, json.GetProperty("userId").GetInt64());
        Assert.Equal("Alerta", json.GetProperty("title").GetString());
        Assert.Equal(25, json.GetProperty("patientId").GetInt64());
    }
}
