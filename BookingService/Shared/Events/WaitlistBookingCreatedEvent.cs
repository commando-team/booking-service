namespace Shared.Events;

public record WaitlistBookingCreatedEvent(
    Guid WaitlistEntryId,
    Guid BookingId,
    Guid ResourceId,
    Guid UserId,
    DateTimeOffset From,
    DateTimeOffset To,
    DateTimeOffset CreatedAt
);