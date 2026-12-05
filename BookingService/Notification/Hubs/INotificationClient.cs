using Saunter.Attributes;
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
    [Channel(nameof(OnBookingCreated), Description = "Канал уведомлений о создании бронирования")]
    [SubscribeOperation(typeof(BookingNotificationMessage), Summary = "Событие создания нового бронирования")]
    Task OnBookingCreated(BookingNotificationMessage notification);
    
    [Channel(nameof(OnBookingStatusChanged), Description = "Канал уведомлений об изменении статуса бронирования")]
    [SubscribeOperation(typeof(BookingNotificationMessage), Summary = "Событие изменения статуса бронирования")]
    Task OnBookingStatusChanged(BookingNotificationMessage notification);
    
    [Channel(nameof(OnBookingCancelled), Description = "Канал уведомлений об отмене бронирования")]
    [SubscribeOperation(typeof(BookingNotificationMessage), Summary = "Событие отмены бронирования")]
    Task OnBookingCancelled(BookingNotificationMessage notification);
    
    [Channel(nameof(OnSlotReleased), Description = "Канал уведомлений об освобождении слота")]
    [SubscribeOperation(typeof(SlotReleasedMessage), Summary = "Событие освобождения временного слота")]
    Task OnSlotReleased(SlotReleasedMessage notification);
}