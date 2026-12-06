using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Notification.Hubs;
using Shared.Events;

namespace Notification.Consumers;

public class BookingCreatedConsumer(
    IHubContext<NotificationHub, INotificationClient> hubContext,
    ILogger<BookingCreatedConsumer> logger) : IConsumer<BookingCreatedEvent>
{
    public async Task Consume(ConsumeContext<BookingCreatedEvent> context)
    {
        var @event = context.Message;
        var payload = JsonSerializer.Serialize(@event);

        await hubContext.Clients
            .Group(@event.ResourceId.ToString())
            .OnBookingCreatedEvent(payload);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(@event.UserId))
            .OnBookingCreatedEvent(payload);

        logger.LogInformation(
            "Sent BookingCreatedEvent notification for booking {BookingId} (resource {ResourceId})",
            @event.BookingId, @event.ResourceId);
    }
}