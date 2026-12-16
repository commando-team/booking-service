using API.Entities;
using Shared.Enums;

namespace API.Repositories;

public interface IBookingRepository
{
    Task<Booking?> GetByIdAsync(Guid bookingId);

    Task<IReadOnlyList<Booking>> GetByUserIdAsync(Guid userId);

    Task<long> CountActiveByUserIdAsync(Guid userId, DateTimeOffset activeAfter);

    Task AddAsync(Booking booking);

    Task<Booking?> GetByTimeSpanAsync(Guid resourceId, DateTimeOffset from, DateTimeOffset to);

    Task<Booking?> GetByTimeSpanExcludingAsync(Guid resourceId, DateTimeOffset from, DateTimeOffset to, Guid excludeBookingId);

    Task<IReadOnlyList<Booking>> GetActiveBookingsByResourceIdsAsync(
        IEnumerable<Guid> resourceIds,
        DateTimeOffset from,
        DateTimeOffset to
    );

    Task<IReadOnlyList<Booking>> GetActiveByResourceIdAsync(Guid resourceId, DateTimeOffset activeAfter);

    Task CancelActiveByResourceIdAsync(Guid resourceId, DateTimeOffset activeAfter);

    Task UpdateStatusAsync(Guid bookingId, BookingStatus status);

    Task UpdateEndTimeAsync(Guid bookingId, DateTimeOffset newTo);

    Task DeleteAsync(Guid bookingId);
}