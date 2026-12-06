using System.Diagnostics;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Notification.Hubs;
using Shared.Correlation;
using Shared.Enums;
using Shared.Events;

namespace Notification.Consumers;

public class BookingCreatedConsumer(
    IHubContext<NotificationHub, INotificationClient> hubContext,
    ILogger<BookingCreatedConsumer> logger) : IConsumer<BookingCreatedEvent>
{
    public async Task Consume(ConsumeContext<BookingCreatedEvent> context)
    {
        var evt = context.Message;
        var traceId = Activity.Current?.TraceId.ToString();
        var correlationId = CorrelationContext.Current;

        var message = new BookingNotificationMessage(
            evt.BookingId,
            evt.ResourceId,
            evt.UserId,
            BookingStatus.Pending,
            $"Создана бронь с {evt.From:HH:mm} до {evt.To:HH:mm}. Ожидает подтверждения.",
            evt.CreatedAt,
            correlationId,
            traceId);

        await hubContext.Clients
            .Group(evt.ResourceId.ToString())
            .OnBookingCreated(message);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(evt.UserId))
            .OnBookingCreated(message);

        logger.LogInformation(
            "Sent OnBookingCreated notification for booking {BookingId} (resource {ResourceId})",
            evt.BookingId, evt.ResourceId);
    }
}