using API.Entities;

namespace API.Interfaces;

public interface IWaitlistService
{
    Task<Guid> JoinWaitlist(Guid resourceId, DateTimeOffset from, DateTimeOffset to);

    Task<IReadOnlyList<WaitlistEntry>> GetMyWaitlist();

    Task<WaitlistEntry> GetWaitlistEntry(Guid entryId);

    Task LeaveWaitlist(Guid entryId);

    Task ProcessCancelledBookingAsync(Guid cancelledBookingId, CancellationToken ct = default);
}