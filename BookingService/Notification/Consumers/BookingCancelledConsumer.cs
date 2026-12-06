using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Notification.Hubs;
using Shared.Events;

namespace Notification.Consumers;

public class BookingCancelledConsumer(
    IHubContext<NotificationHub, INotificationClient> hubContext,
    ILogger<BookingCancelledConsumer> logger) : IConsumer<BookingCancelledEvent>
{
    public async Task Consume(ConsumeContext<BookingCancelledEvent> context)
    {
        var @event = context.Message;
        var payload = JsonSerializer.Serialize(@event);

        await hubContext.Clients
            .Group(@event.ResourceId.ToString())
            .OnBookingCancelledEvent(payload);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(@event.UserId))
            .OnBookingCancelledEvent(payload);

        logger.LogInformation(
            "Sent BookingCancelledEvent notification for booking {BookingId} (resource {ResourceId})",
            @event.BookingId, @event.ResourceId);
    }
}