using API.Entities;
using API.Exceptions;
using API.Interfaces;
using API.Repositories;
using API.Telemetry;
using MassTransit;
using Shared.Enums;
using Shared.Events;
using Shared.Locking;

namespace API.Services;

public class WaitlistService(
    IWaitlistRepository waitlistRepository,
    IBookingRepository bookingRepository,
    IResourceRepository resourceRepository,
    ICurrentUserService currentUserService,
    IPublishEndpoint publishEndpoint,
    ILeaseLockService leaseLock,
    ILogger<WaitlistService> logger
) : IWaitlistService
{
    private static readonly TimeSpan LockDuration = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(3);

    public async Task<Guid> JoinWaitlist(Guid resourceId, DateTimeOffset from, DateTimeOffset to)
    {
        if (from >= to)
            throw new BadRequestException("Waitlist start time must be earlier than end time.");

        if (from < DateTimeOffset.UtcNow)
            throw new BadRequestException("Cannot join waitlist for a time slot in the past.");

        var resource = await resourceRepository.GetByIdAsync(resourceId);
        if (resource is null)
            throw new NotFoundException($"Resource with ID {resourceId} was not found.");

        var overlappingBooking = await bookingRepository.GetByTimeSpanAsync(resourceId, from, to);
        if (overlappingBooking is null)
            throw new BadRequestException("The selected time slot is available. You can book it directly.");

        var existingEntry = await waitlistRepository.GetActiveOverlappingByUserAsync(
            resourceId, currentUserService.UserId, from, to);
        if (existingEntry is not null)
            throw new ConflictException("You are already in the waitlist for an overlapping time slot.");

        var entry = new WaitlistEntry(resourceId, currentUserService.UserId, from, to);
        await waitlistRepository.AddAsync(entry);

        return entry.Id;
    }

    public async Task<IReadOnlyList<WaitlistEntry>> GetMyWaitlist()
    {
        return await waitlistRepository.GetByUserIdAsync(currentUserService.UserId);
    }

    public async Task<WaitlistEntry> GetWaitlistEntry(Guid entryId)
    {
        var entry = await waitlistRepository.GetByIdAsync(entryId);
        if (entry is null)
            throw new NotFoundException($"Waitlist entry with ID {entryId} was not found.");

        if (entry.UserId != currentUserService.UserId)
            throw new ForbiddenException("You are not authorized to view this waitlist entry.");

        return entry;
    }

    public async Task LeaveWaitlist(Guid entryId)
    {
        var entry = await waitlistRepository.GetByIdAsync(entryId);
        if (entry is null)
            throw new NotFoundException($"Waitlist entry with ID {entryId} was not found.");

        if (entry.UserId != currentUserService.UserId)
            throw new ForbiddenException("You are not authorized to cancel this waitlist entry.");

        if (entry.Status == WaitlistStatus.Cancelled)
            return;

        if (entry.Status != WaitlistStatus.Waiting)
            throw new BadRequestException($"Cannot cancel waitlist entry in status {entry.Status}.");

        await waitlistRepository.UpdateStatusAsync(entryId, WaitlistStatus.Cancelled);
    }

    public async Task ProcessCancelledBookingAsync(Guid cancelledBookingId, CancellationToken ct = default)
    {
        var cancelledBooking = await bookingRepository.GetByIdAsync(cancelledBookingId);
        if (cancelledBooking is null)
            return;

        if (cancelledBooking.Status is not (BookingStatus.Cancelled or BookingStatus.AutoCancelled))
            return;

        var resource = await resourceRepository.GetByIdAsync(cancelledBooking.ResourceId);
        if (resource is null)
            return;

        var candidates = await waitlistRepository.GetWaitingCandidatesAsync(
            cancelledBooking.ResourceId,
            cancelledBooking.From,
            cancelledBooking.To);

        if (candidates.Count == 0)
            return;

        foreach (var candidate in candidates)
        {
            ct.ThrowIfCancellationRequested();

            var now = DateTimeOffset.UtcNow;
            if (candidate.From <= now)
            {
                await waitlistRepository.UpdateStatusAsync(candidate.Id, WaitlistStatus.Expired);
                continue;
            }

            var lockKey = $"booking:resource:{candidate.ResourceId}";
            var acquired = await leaseLock.TryAcquireWithWaitAsync(lockKey, LockDuration, LockTimeout, ct);
            if (!acquired)
                continue;

            Booking? createdBooking = null;
            try
            {
                var overlappingBooking = await bookingRepository.GetByTimeSpanAsync(
                    candidate.ResourceId,
                    candidate.From,
                    candidate.To);

                if (overlappingBooking is not null)
                    continue;

                var newBooking = new Booking(candidate.ResourceId, candidate.UserId, candidate.From, candidate.To);

                var claimed = await waitlistRepository.TryMarkAsFulfilledAsync(candidate.Id, newBooking.Id);
                if (!claimed)
                    continue;

                await bookingRepository.AddAsync(newBooking);
                BookingMetrics.BookingCreated();
                createdBooking = newBooking;
            }
            finally
            {
                await leaseLock.ReleaseAsync(lockKey, CancellationToken.None);
            }

            await publishEndpoint.Publish(new BookingCreatedEvent(
                createdBooking.Id,
                createdBooking.ResourceId,
                createdBooking.UserId,
                createdBooking.From,
                createdBooking.To,
                now), ct);

            await publishEndpoint.Publish(new WaitlistBookingCreatedEvent(
                candidate.Id,
                createdBooking.Id,
                createdBooking.ResourceId,
                createdBooking.UserId,
                createdBooking.From,
                createdBooking.To,
                now), ct);

            logger.LogInformation(
                "Waitlist entry {WaitlistEntryId} fulfilled with new Pending booking {BookingId} for user {UserId}",
                candidate.Id, createdBooking.Id, candidate.UserId);
        }
    }
}