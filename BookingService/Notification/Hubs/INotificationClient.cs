using Shared.Enums;

namespace Notification.Hubs;

public record BookingNotificationMessage(
    Guid BookingId,
    Guid ResourceId,
    Guid UserId,
    BookingStatus Status,
    string Message,
    DateTimeOffset Timestamp,
    string? CorrelationId = null,
    string? TraceId = null
);

public record SlotReleasedMessage(
    Guid BookingId,
    Guid ResourceId,
    DateTimeOffset From,
    DateTimeOffset To,
    string Message,
    DateTimeOffset ReleasedAt,
    string? CorrelationId = null,
    string? TraceId = null
);

public interface INotificationClient
{
    Task OnBookingCreated(BookingNotificationMessage message);
    Task OnBookingStatusChanged(BookingNotificationMessage message);
    Task OnBookingCancelled(BookingNotificationMessage message);
    Task OnSlotReleased(SlotReleasedMessage message);
    Task OnWaitlistBookingCreated(BookingNotificationMessage message);
}