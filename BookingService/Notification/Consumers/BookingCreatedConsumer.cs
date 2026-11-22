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
    ILogger<BookingCreatedConsumer> logger
) : IConsumer<BookingCreatedEvent>
{
    public async Task Consume(ConsumeContext<BookingCreatedEvent> context)
    {
        var evt = context.Message;
        var traceId = Activity.Current?.TraceId.ToString();
        var correlationId = CorrelationContext.Current;

        logger.LogInformation(
            "Consumed BookingCreatedEvent for booking {BookingId}, resource {ResourceId}, user {UserId}",
            evt.BookingId, evt.ResourceId, evt.UserId);

        var notification = new BookingNotificationMessage(
            evt.BookingId,
            evt.ResourceId,
            evt.UserId,
            BookingStatus.Pending,
            $"Создана бронь на слот с {evt.From:HH:mm} до {evt.To:HH:mm}. Подтвердите присутствие.",
            evt.CreatedAt,
            correlationId,
            traceId);

        await hubContext.Clients
            .Group(NotificationHub.ResourceGroup(evt.ResourceId.ToString()))
            .OnBookingCreated(notification);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(evt.UserId.ToString()))
            .OnBookingCreated(notification);
    }
}