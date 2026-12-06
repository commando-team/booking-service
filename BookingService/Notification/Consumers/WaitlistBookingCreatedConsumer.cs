using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Notification.Hubs;
using Shared.Events;

namespace Notification.Consumers;

public class WaitlistBookingCreatedConsumer(
    IHubContext<NotificationHub, INotificationClient> hubContext,
    ILogger<WaitlistBookingCreatedConsumer> logger) : IConsumer<WaitlistBookingCreatedEvent>
{
    public async Task Consume(ConsumeContext<WaitlistBookingCreatedEvent> context)
    {
        var @event = context.Message;
        var payload = JsonSerializer.Serialize(@event);

        await hubContext.Clients
            .Group(NotificationHub.UserGroup(@event.UserId))
            .OnWaitlistBookingCreatedEvent(payload);

        logger.LogInformation(
            "Sent WaitlistBookingCreatedEvent notification for waitlist entry {WaitlistEntryId} -> booking {BookingId} (user {UserId})",
            @event.WaitlistEntryId, @event.BookingId, @event.UserId);
    }
}