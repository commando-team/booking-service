using API.Entities;
using Shared.Enums;

namespace API.Repositories;

public interface IWaitlistRepository
{
    Task<WaitlistEntry?> GetByIdAsync(Guid id);

    Task<IReadOnlyList<WaitlistEntry>> GetByUserIdAsync(Guid userId);

    Task<WaitlistEntry?> GetActiveOverlappingByUserAsync(
        Guid resourceId,
        Guid userId,
        DateTimeOffset from,
        DateTimeOffset to);

    Task<IReadOnlyList<WaitlistEntry>> GetWaitingCandidatesAsync(
        Guid resourceId,
        DateTimeOffset from,
        DateTimeOffset to);

    Task AddAsync(WaitlistEntry entry);

    Task UpdateStatusAsync(Guid id, WaitlistStatus status);

    Task CancelAllWaitingByResourceIdAsync(Guid resourceId);

    Task<bool> TryMarkAsFulfilledAsync(Guid id, Guid bookingId);
}