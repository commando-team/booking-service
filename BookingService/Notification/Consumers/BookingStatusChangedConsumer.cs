using System.Diagnostics;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Notification.Hubs;
using Shared.Correlation;
using Shared.Enums;
using Shared.Events;

namespace Notification.Consumers;

public class BookingStatusChangedConsumer(
    IHubContext<NotificationHub, INotificationClient> hubContext,
    ILogger<BookingStatusChangedConsumer> logger
) : IConsumer<BookingStatusChangedEvent>
{
    public async Task Consume(ConsumeContext<BookingStatusChangedEvent> context)
    {
        var evt = context.Message;
        var traceId = Activity.Current?.TraceId.ToString();
        var correlationId = CorrelationContext.Current;

        logger.LogInformation(
            "Consumed BookingStatusChangedEvent for booking {BookingId}, new status {Status}",
            evt.BookingId, evt.Status);

        var text = evt.Status switch
        {
            BookingStatus.AutoCancelled => "Ваша бронь отменена из-за отсутствия подтверждения.",
            BookingStatus.Confirmed => "Ваша бронь подтверждена.",
            BookingStatus.Cancelled => "Ваша бронь отменена.",
            _ => $"Статус вашей брони изменён на {evt.Status}."
        };

        var notification = new BookingNotificationMessage(
            evt.BookingId,
            evt.ResourceId,
            evt.UserId,
            evt.Status,
            text,
            evt.ChangedAt,
            correlationId,
            traceId);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(evt.UserId.ToString()))
            .OnBookingStatusChanged(notification);
    }
}