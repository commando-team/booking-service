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
    ILogger<BookingStatusChangedConsumer> logger) : IConsumer<BookingStatusChangedEvent>
{
    public async Task Consume(ConsumeContext<BookingStatusChangedEvent> context)
    {
        var evt = context.Message;
        var traceId = Activity.Current?.TraceId.ToString();
        var correlationId = CorrelationContext.Current;

        var text = evt.Status switch
        {
            BookingStatus.Confirmed => "Бронирование подтверждено.",
            BookingStatus.AutoCancelled => "Бронирование автоматически отменено (не подтверждено вовремя).",
            BookingStatus.Cancelled => "Бронирование отменено.",
            _ => $"Статус бронирования изменён на {evt.Status}."
        };

        var message = new BookingNotificationMessage(
            evt.BookingId,
            evt.ResourceId,
            evt.UserId,
            evt.Status,
            text,
            evt.ChangedAt,
            correlationId,
            traceId);

        await hubContext.Clients
            .Group(evt.ResourceId.ToString())
            .OnBookingStatusChanged(message);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(evt.UserId))
            .OnBookingStatusChanged(message);

        logger.LogInformation(
            "Sent OnBookingStatusChanged ({Status}) notification for booking {BookingId}",
            evt.Status, evt.BookingId);
    }
}