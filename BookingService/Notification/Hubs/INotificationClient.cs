using Shared.Enums;

namespace Notification.Hubs;

public record BookingNotificationMessage(
    Guid BookingId,
    Guid ResourceId,
    Guid UserId,
    BookingStatus Status,
    string Message,
    DateTimeOffset Timestamp,
    string? CorrelationId,
    string? TraceId
);

public record SlotReleasedMessage(
    Guid BookingId,
    Guid ResourceId,
    DateTimeOffset From,
    DateTimeOffset To,
    string Message,
    DateTimeOffset ReleasedAt,
    string? CorrelationId,
    string? TraceId
);

public interface INotificationClient
{
    Task OnBookingCreated(BookingNotificationMessage notification);
    Task OnBookingStatusChanged(BookingNotificationMessage notification);
    Task OnBookingCancelled(BookingNotificationMessage notification);
    Task OnSlotReleased(SlotReleasedMessage notification);
}