using API.Entities;
using API.Exceptions;
using API.Interfaces;
using API.Options;
using API.Repositories;
using API.Telemetry;
using MassTransit;
using Microsoft.Extensions.Options;
using Shared.Enums;
using Shared.Events;
using Shared.Locking;

namespace API.Services;

public class BookingService(
    IBookingRepository bookingRepository,
    IResourceRepository resourceRepository,
    ICurrentUserService currentUserService,
    IPublishEndpoint publishEndpoint,
    ILeaseLockService leaseLock,
    IOptions<BookingPolicyOptions> policyOptions,
    ILogger<BookingService> logger
) : IBookingService
{
    private static readonly TimeSpan LockDuration = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(3);
    private readonly BookingPolicyOptions _policy = policyOptions.Value;

    public async Task<Booking> GetBooking(Guid bookingId)
    {
        var booking = await bookingRepository.GetByIdAsync(bookingId);
        if (booking is null)
        {
            logger.LogWarning("Booking {BookingId} was not found", bookingId);
            throw new NotFoundException($"Booking with ID {bookingId} was not found.");
        }

        return booking;
    }

    public async Task<IReadOnlyList<Booking>> GetUserBookings(Guid userId)
    {
        return await bookingRepository.GetByUserIdAsync(userId);
    }

    public async Task<Guid> CreateBooking(Guid resourceId, DateTimeOffset from, DateTimeOffset to)
    {
        var now = DateTimeOffset.UtcNow;

        if (from >= to)
            throw new BadRequestException("Booking start time must be earlier than end time.");

        if (from < now)
            throw new BadRequestException("Cannot create a booking in the past.");

        ValidateDurationAndHorizon(from, to, now);

        var resource = await resourceRepository.GetByIdAsync(resourceId);
        if (resource is null)
            throw new NotFoundException($"Resource with ID {resourceId} was not found.");

        ValidateResourceSchedule(resource, from, to);

        var activeCount = await bookingRepository.CountActiveByUserIdAsync(currentUserService.UserId, now);
        if (activeCount >= _policy.MaxActiveBookingsPerUser)
        {
            throw new BadRequestException(
                $"Active bookings limit ({_policy.MaxActiveBookingsPerUser}) reached.");
        }

        var lockKey = $"booking:resource:{resourceId}";
        var acquired = await leaseLock.TryAcquireWithWaitAsync(lockKey, LockDuration, LockTimeout);
        if (!acquired)
        {
            BookingMetrics.BookingConflict();
            throw new ConflictException("The resource is currently being booked by another request. Please try again.");
        }

        Booking booking;
        try
        {
            var checkFrom = from.AddMinutes(-resource.BufferMinutes);
            var checkTo = to.AddMinutes(resource.BufferMinutes);

            var overlappingBooking = await bookingRepository.GetByTimeSpanAsync(resourceId, checkFrom, checkTo);
            if (overlappingBooking is not null)
            {
                BookingMetrics.BookingConflict();
                logger.LogWarning("Booking conflict for resource {ResourceId} from {From:O} to {To:O} by user {UserId}", resourceId, from, to, currentUserService.UserId);
                throw new ConflictException(resource.BufferMinutes > 0
                    ? $"The selected time slot overlaps an existing booking or its {resource.BufferMinutes}-minute buffer."
                    : "The selected time slot is already booked.");
            }

            booking = new Booking(resourceId, currentUserService.UserId, from, to);
            await bookingRepository.AddAsync(booking);
            BookingMetrics.BookingCreated();
        }
        finally
        {
            await leaseLock.ReleaseAsync(lockKey);
        }

        await publishEndpoint.Publish(new BookingCreatedEvent(
            booking.Id,
            booking.ResourceId,
            booking.UserId,
            booking.From,
            booking.To,
            DateTimeOffset.UtcNow)
        );

        logger.LogInformation("Booking {BookingId} created for resource {ResourceId} by user {UserId} ({From:O} - {To:O})", booking.Id, booking.ResourceId, booking.UserId, booking.From, booking.To);

        return booking.Id;
    }

    public async Task ConfirmBooking(Guid bookingId)
    {
        var booking = await bookingRepository.GetByIdAsync(bookingId);
        if (booking is null)
            throw new NotFoundException($"Booking with ID {bookingId} was not found.");

        if (booking.UserId != currentUserService.UserId)
        {
            logger.LogWarning("User {UserId} attempted to confirm booking {BookingId} owned by {OwnerId}", currentUserService.UserId, bookingId, booking.UserId);
            throw new ForbiddenException("You are not authorized to confirm this booking.");
        }

        if (booking.Status is BookingStatus.Cancelled or BookingStatus.AutoCancelled)
            throw new BadRequestException("Cannot confirm a cancelled booking.");

        if (booking.Status == BookingStatus.Confirmed)
            return;

        await bookingRepository.UpdateStatusAsync(bookingId, BookingStatus.Confirmed);
        BookingMetrics.BookingConfirmed();

        await publishEndpoint.Publish(new BookingStatusChangedEvent(
            booking.Id,
            booking.ResourceId,
            booking.UserId,
            BookingStatus.Confirmed,
            DateTimeOffset.UtcNow)
        );

        logger.LogInformation("Booking {BookingId} confirmed by user {UserId}", bookingId, currentUserService.UserId);
    }

    public async Task CancelBooking(Guid bookingId)
    {
        var booking = await bookingRepository.GetByIdAsync(bookingId);
        if (booking is null)
            throw new NotFoundException($"Booking with ID {bookingId} was not found.");

        if (booking.UserId != currentUserService.UserId)
        {
            throw new ForbiddenException("You are not authorized to cancel this booking.");
        }

        if (booking.Status is BookingStatus.Cancelled or BookingStatus.AutoCancelled)
            return;

        await bookingRepository.UpdateStatusAsync(booking.Id, BookingStatus.Cancelled);
        BookingMetrics.BookingCancelledByUser();

        var cancelledAt = DateTimeOffset.UtcNow;

        await publishEndpoint.Publish(new BookingCancelledEvent(
            booking.Id,
            booking.ResourceId,
            booking.UserId,
            booking.From,
            booking.To,
            cancelledAt)
        );

        await publishEndpoint.Publish(new BookingStatusChangedEvent(
            booking.Id,
            booking.ResourceId,
            booking.UserId,
            BookingStatus.Cancelled,
            cancelledAt)
        );

        logger.LogInformation("Booking {BookingId} cancelled by user {UserId}", bookingId, currentUserService.UserId);
    }

    public async Task CheckOutBooking(Guid bookingId)
    {
        var booking = await bookingRepository.GetByIdAsync(bookingId);
        if (booking is null)
            throw new NotFoundException($"Booking with ID {bookingId} was not found.");

        if (booking.UserId != currentUserService.UserId)
            throw new ForbiddenException("You are not authorized to check out this booking.");

        if (booking.Status != BookingStatus.Confirmed)
            throw new BadRequestException("Only confirmed bookings can be checked out early.");

        var now = DateTimeOffset.UtcNow;
        if (now <= booking.From)
            throw new BadRequestException("Cannot check out before the booking starts. Cancel it instead.");

        if (now >= booking.To)
            throw new BadRequestException("Booking has already ended.");

        await bookingRepository.UpdateEndTimeAsync(bookingId, now);

        await publishEndpoint.Publish(new BookingTimeUpdatedEvent(
            booking.Id,
            booking.ResourceId,
            booking.UserId,
            booking.From,
            now,
            "checkout",
            now)
        );

        logger.LogInformation("Booking {BookingId} checked out early at {CheckOutAt:O} by user {UserId}", bookingId, now, currentUserService.UserId);
    }

    public async Task ExtendBooking(Guid bookingId, int additionalMinutes)
    {
        if (additionalMinutes <= 0)
            throw new BadRequestException("Additional minutes must be positive.");

        var booking = await bookingRepository.GetByIdAsync(bookingId);
        if (booking is null)
            throw new NotFoundException($"Booking with ID {bookingId} was not found.");

        if (booking.UserId != currentUserService.UserId)
            throw new ForbiddenException("You are not authorized to extend this booking.");

        if (booking.Status is BookingStatus.Cancelled or BookingStatus.AutoCancelled)
            throw new BadRequestException("Cannot extend a cancelled booking.");

        var now = DateTimeOffset.UtcNow;
        if (booking.To <= now)
            throw new BadRequestException("Cannot extend a booking that has already ended.");

        var newTo = booking.To.AddMinutes(additionalMinutes);
        ValidateDurationAndHorizon(booking.From, newTo, now);

        var resource = await resourceRepository.GetByIdAsync(booking.ResourceId);
        if (resource is null)
            throw new NotFoundException($"Resource with ID {booking.ResourceId} was not found.");

        ValidateResourceSchedule(resource, booking.From, newTo);

        var lockKey = $"booking:resource:{booking.ResourceId}";
        var acquired = await leaseLock.TryAcquireWithWaitAsync(lockKey, LockDuration, LockTimeout);
        if (!acquired)
        {
            BookingMetrics.BookingConflict();
            throw new ConflictException("The resource is currently being modified by another request. Please try again.");
        }

        try
        {
            var checkTo = newTo.AddMinutes(resource.BufferMinutes);
            var overlapping = await bookingRepository.GetByTimeSpanExcludingAsync(
                booking.ResourceId,
                booking.To,
                checkTo,
                booking.Id);

            if (overlapping is not null)
            {
                BookingMetrics.BookingConflict();
                throw new ConflictException("Cannot extend booking because the following slot is occupied.");
            }

            await bookingRepository.UpdateEndTimeAsync(bookingId, newTo);
        }
        finally
        {
            await leaseLock.ReleaseAsync(lockKey);
        }

        await publishEndpoint.Publish(new BookingTimeUpdatedEvent(
            booking.Id,
            booking.ResourceId,
            booking.UserId,
            booking.From,
            newTo,
            "extend",
            DateTimeOffset.UtcNow)
        );

        logger.LogInformation("Booking {BookingId} extended to {NewTo:O} by user {UserId}", bookingId, newTo, currentUserService.UserId);
    }

    private void ValidateDurationAndHorizon(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now)
    {
        var durationMinutes = (to - from).TotalMinutes;
        if (durationMinutes < _policy.MinDurationMinutes)
        {
            throw new BadRequestException(
                $"Booking duration must be at least {_policy.MinDurationMinutes} minutes.");
        }

        if (durationMinutes > _policy.MaxDurationMinutes)
        {
            throw new BadRequestException(
                $"Booking duration cannot exceed {_policy.MaxDurationMinutes} minutes.");
        }

        if (to > now.AddDays(_policy.MaxAdvanceDays))
        {
            throw new BadRequestException(
                $"Bookings can only be made up to {_policy.MaxAdvanceDays} days in advance.");
        }
    }

    private static void ValidateResourceSchedule(BookableResource resource, DateTimeOffset from, DateTimeOffset to)
    {
        if (!resource.AllowWeekends)
        {
            if (from.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ||
                to.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                throw new BadRequestException("This resource cannot be booked on weekends.");
            }
        }

        if (resource.WorkStartMinute == 0 && resource.WorkEndMinute == 1440)
            return;

        if (from.Date != to.Date && !(to.Date == from.Date.AddDays(1) && to.TimeOfDay == TimeSpan.Zero))
        {
            throw new BadRequestException("Bookings must stay within a single working day.");
        }

        var fromMinute = (int)from.TimeOfDay.TotalMinutes;
        var toMinute = to.Date > from.Date ? 1440 : (int)to.TimeOfDay.TotalMinutes;

        if (fromMinute < resource.WorkStartMinute || toMinute > resource.WorkEndMinute)
        {
            var startTs = TimeSpan.FromMinutes(resource.WorkStartMinute);
            var endTs = TimeSpan.FromMinutes(resource.WorkEndMinute);
            throw new BadRequestException(
                $"Booking must be within resource working hours ({startTs:hh\\:mm} - {endTs:hh\\:mm}).");
        }
    }
}