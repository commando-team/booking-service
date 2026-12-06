namespace Notification.Hubs;

public interface INotificationClient
{
    Task OnBookingCreatedEvent(string @event);
    Task OnBookingCancelledEvent(string @event);
    Task OnBookingStatusChangedEvent(string @event);
    Task OnWaitlistBookingCreatedEvent(string @event);
}