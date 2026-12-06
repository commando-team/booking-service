using API.Interfaces;
using MassTransit;
using Shared.Events;

namespace API.Consumers;

public class BookingCancelledWaitlistConsumer(
    IWaitlistService waitlistService,
    ILogger<BookingCancelledWaitlistConsumer> logger) : IConsumer<BookingCancelledEvent>
{
    public async Task Consume(ConsumeContext<BookingCancelledEvent> context)
    {
        var @event = context.Message;

        logger.LogInformation(
            "Processing waitlist for cancelled booking {BookingId} (resource {ResourceId})",
            @event.BookingId, @event.ResourceId);

        await waitlistService.ProcessCancelledBookingAsync(@event.BookingId, context.CancellationToken);
    }
}