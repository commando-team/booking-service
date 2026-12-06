using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Notification.Hubs;
using Shared.Events;

namespace Notification.Consumers;

public class BookingStatusChangedConsumer(
    IHubContext<NotificationHub, INotificationClient> hubContext,
    ILogger<BookingStatusChangedConsumer> logger) : IConsumer<BookingStatusChangedEvent>
{
    public async Task Consume(ConsumeContext<BookingStatusChangedEvent> context)
    {
        var @event = context.Message;
        var payload = JsonSerializer.Serialize(@event);

        await hubContext.Clients
            .Group(@event.ResourceId.ToString())
            .OnBookingStatusChangedEvent(payload);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(@event.UserId))
            .OnBookingStatusChangedEvent(payload);

        logger.LogInformation(
            "Sent BookingStatusChangedEvent ({Status}) notification for booking {BookingId}",
            @event.Status, @event.BookingId);
    }
}