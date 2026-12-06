using System.Diagnostics;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Notification.Hubs;
using Shared.Correlation;
using Shared.Enums;
using Shared.Events;

namespace Notification.Consumers;

public class WaitlistBookingCreatedConsumer(
    IHubContext<NotificationHub, INotificationClient> hubContext,
    ILogger<WaitlistBookingCreatedConsumer> logger) : IConsumer<WaitlistBookingCreatedEvent>
{
    public async Task Consume(ConsumeContext<WaitlistBookingCreatedEvent> context)
    {
        var evt = context.Message;
        var traceId = Activity.Current?.TraceId.ToString();
        var correlationId = CorrelationContext.Current;

        var message = new BookingNotificationMessage(
            evt.BookingId,
            evt.ResourceId,
            evt.UserId,
            BookingStatus.Pending,
            $"Слот с {evt.From:HH:mm} до {evt.To:HH:mm} освободился и забронирован для вас из листа ожидания. Подтвердите бронь!",
            evt.CreatedAt,
            correlationId,
            traceId);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(evt.UserId))
            .OnWaitlistBookingCreated(message);

        logger.LogInformation(
            "Sent OnWaitlistBookingCreated notification for waitlist entry {WaitlistEntryId} -> booking {BookingId} (user {UserId})",
            evt.WaitlistEntryId, evt.BookingId, evt.UserId);
    }
}