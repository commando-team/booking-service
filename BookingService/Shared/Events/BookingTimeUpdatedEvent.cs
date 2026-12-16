namespace Shared.Events;

public record BookingTimeUpdatedEvent(
    Guid BookingId,
    Guid ResourceId,
    Guid UserId,
    DateTimeOffset From,
    DateTimeOffset To,
    string Reason,
    DateTimeOffset UpdatedAt
);