using System.Diagnostics;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Notification.Hubs;
using Shared.Correlation;
using Shared.Enums;
using Shared.Events;

namespace Notification.Consumers;

public class BookingTimeUpdatedConsumer(
    IHubContext<NotificationHub, INotificationClient> hubContext,
    ILogger<BookingTimeUpdatedConsumer> logger) : IConsumer<BookingTimeUpdatedEvent>
{
    public async Task Consume(ConsumeContext<BookingTimeUpdatedEvent> context)
    {
        var evt = context.Message;
        var traceId = Activity.Current?.TraceId.ToString();
        var correlationId = CorrelationContext.Current;

        var text = evt.Reason == "checkout"
            ? $"Бронь завершена досрочно в {evt.To:HH:mm}."
            : $"Бронь продлена до {evt.To:HH:mm}.";

        var message = new BookingNotificationMessage(
            evt.BookingId,
            evt.ResourceId,
            evt.UserId,
            BookingStatus.Confirmed,
            text,
            evt.UpdatedAt,
            correlationId,
            traceId);

        await hubContext.Clients
            .Group(evt.ResourceId.ToString())
            .OnBookingStatusChanged(message);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(evt.UserId))
            .OnBookingStatusChanged(message);

        logger.LogInformation(
            "Sent OnBookingStatusChanged ({Reason}) notification for booking {BookingId}",
            evt.Reason, evt.BookingId);
    }
}