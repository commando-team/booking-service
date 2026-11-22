using System.Diagnostics;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Notification.Hubs;
using Shared.Correlation;
using Shared.Enums;
using Shared.Events;

namespace Notification.Consumers;

public class BookingCancelledConsumer(
    IHubContext<NotificationHub, INotificationClient> hubContext,
    ILogger<BookingCancelledConsumer> logger
) : IConsumer<BookingCancelledEvent>
{
    public async Task Consume(ConsumeContext<BookingCancelledEvent> context)
    {
        var evt = context.Message;
        var traceId = Activity.Current?.TraceId.ToString();
        var correlationId = CorrelationContext.Current;

        logger.LogInformation(
            "Consumed BookingCancelledEvent for booking {BookingId}, resource {ResourceId} ({From:O} - {To:O})",
            evt.BookingId, evt.ResourceId, evt.From, evt.To);

        var personal = new BookingNotificationMessage(
            evt.BookingId,
            evt.ResourceId,
            evt.UserId,
            BookingStatus.Cancelled,
            $"Бронь слота с {evt.From:HH:mm} до {evt.To:HH:mm} отменена.",
            evt.CancelledAt,
            correlationId,
            traceId);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(evt.UserId.ToString()))
            .OnBookingCancelled(personal);

        var broadcast = new SlotReleasedMessage(
            evt.BookingId,
            evt.ResourceId,
            evt.From,
            evt.To,
            $"Слот с {evt.From:HH:mm} до {evt.To:HH:mm} освободился",
            evt.CancelledAt,
            correlationId,
            traceId);

        await hubContext.Clients.All.OnSlotReleased(broadcast);
    }
}