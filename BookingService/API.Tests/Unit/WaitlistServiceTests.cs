using API.Entities;
using API.Exceptions;
using API.Interfaces;
using API.Repositories;
using API.Services;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using Shared.Enums;
using Shared.Events;
using Shared.Locking;

namespace API.Tests.Unit;

[TestFixture]
public sealed class WaitlistServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _resourceId = Guid.NewGuid();
    private Mock<IWaitlistRepository> _waitlist = null!;
    private Mock<IBookingRepository> _bookings = null!;
    private Mock<IResourceRepository> _resources = null!;
    private Mock<ICurrentUserService> _currentUser = null!;
    private Mock<IPublishEndpoint> _publisher = null!;
    private Mock<ILeaseLockService> _leaseLock = null!;
    private WaitlistService _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _waitlist = new Mock<IWaitlistRepository>();
        _bookings = new Mock<IBookingRepository>();
        _resources = new Mock<IResourceRepository>();
        _currentUser = new Mock<ICurrentUserService>();
        _publisher = new Mock<IPublishEndpoint>();
        _leaseLock = new Mock<ILeaseLockService>();
        _currentUser.SetupGet(x => x.UserId).Returns(_userId);
        _leaseLock.Setup(x => x.TryAcquireWithWaitAsync(
                It.IsAny<string>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _leaseLock.Setup(x => x.ReleaseAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _publisher.Setup(x => x.Publish(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _sut = new WaitlistService(
            _waitlist.Object,
            _bookings.Object,
            _resources.Object,
            _currentUser.Object,
            _publisher.Object,
            _leaseLock.Object,
            NullLogger<WaitlistService>.Instance);
    }

    [Test]
    public void JoinWaitlist_WhenRangeIsInvalid_ThrowsBadRequestBeforeRepositoryCalls()
    {
        var from = DateTimeOffset.UtcNow.AddHours(2);

        Assert.That(async () => await _sut.JoinWaitlist(_resourceId, from, from), Throws.TypeOf<BadRequestException>());
        _resources.Verify(x => x.GetByIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public void JoinWaitlist_WhenSlotIsInPast_ThrowsBadRequestBeforeRepositoryCalls()
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-2);

        Assert.That(async () => await _sut.JoinWaitlist(_resourceId, from, from.AddHours(1)), Throws.TypeOf<BadRequestException>());
        _resources.Verify(x => x.GetByIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public void JoinWaitlist_WhenResourceDoesNotExist_ThrowsNotFound()
    {
        _resources.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync((BookableResource?)null);
        var from = FutureStart();

        Assert.That(async () => await _sut.JoinWaitlist(_resourceId, from, from.AddHours(1)), Throws.TypeOf<NotFoundException>());
    }

    [Test]
    public void JoinWaitlist_WhenSlotIsAvailable_ThrowsBadRequest()
    {
        var from = FutureStart();
        ConfigureResourceAndNoBooking(from);

        Assert.That(async () => await _sut.JoinWaitlist(_resourceId, from, from.AddHours(1)), Throws.TypeOf<BadRequestException>());
        _waitlist.Verify(x => x.AddAsync(It.IsAny<WaitlistEntry>()), Times.Never);
    }

    [Test]
    public void JoinWaitlist_WhenUserAlreadyHasOverlappingEntry_ThrowsConflict()
    {
        var from = FutureStart();
        ConfigureResourceAndOverlappingBooking(from);
        _waitlist.Setup(x => x.GetActiveOverlappingByUserAsync(_resourceId, _userId, from, from.AddHours(1)))
            .ReturnsAsync(Entry());

        Assert.That(async () => await _sut.JoinWaitlist(_resourceId, from, from.AddHours(1)), Throws.TypeOf<ConflictException>());
        _waitlist.Verify(x => x.AddAsync(It.IsAny<WaitlistEntry>()), Times.Never);
    }

    [Test]
    public async Task JoinWaitlist_WhenSlotIsOccupiedAndNoDuplicate_AddsEntryForCurrentUser()
    {
        var from = FutureStart();
        ConfigureResourceAndOverlappingBooking(from);
        WaitlistEntry? created = null;
        _waitlist.Setup(x => x.GetActiveOverlappingByUserAsync(_resourceId, _userId, from, from.AddHours(1)))
            .ReturnsAsync((WaitlistEntry?)null);
        _waitlist.Setup(x => x.AddAsync(It.IsAny<WaitlistEntry>()))
            .Callback<WaitlistEntry>(entry => created = entry)
            .Returns(Task.CompletedTask);

        var entryId = await _sut.JoinWaitlist(_resourceId, from, from.AddHours(1));

        Assert.That(created, Is.Not.Null);
        Assert.That(entryId, Is.EqualTo(created!.Id));
        Assert.That(created.ResourceId, Is.EqualTo(_resourceId));
        Assert.That(created.UserId, Is.EqualTo(_userId));
        Assert.That(created.Status, Is.EqualTo(WaitlistStatus.Waiting));
    }

    [Test]
    public async Task GetMyWaitlist_UsesCurrentUserId()
    {
        IReadOnlyList<WaitlistEntry> expected = [Entry()];
        _waitlist.Setup(x => x.GetByUserIdAsync(_userId)).ReturnsAsync(expected);

        var result = await _sut.GetMyWaitlist();

        Assert.That(result, Is.SameAs(expected));
    }

    [Test]
    public async Task GetWaitlistEntry_WhenOwnedByCurrentUser_ReturnsEntry()
    {
        var entry = Entry();
        _waitlist.Setup(x => x.GetByIdAsync(entry.Id)).ReturnsAsync(entry);

        var result = await _sut.GetWaitlistEntry(entry.Id);

        Assert.That(result, Is.SameAs(entry));
    }

    [Test]
    public void GetWaitlistEntry_WhenMissing_ThrowsNotFound()
    {
        var entryId = Guid.NewGuid();
        _waitlist.Setup(x => x.GetByIdAsync(entryId)).ReturnsAsync((WaitlistEntry?)null);

        Assert.That(async () => await _sut.GetWaitlistEntry(entryId), Throws.TypeOf<NotFoundException>());
    }

    [Test]
    public void GetWaitlistEntry_WhenOwnedByAnotherUser_ThrowsForbidden()
    {
        var entry = Entry(Guid.NewGuid());
        _waitlist.Setup(x => x.GetByIdAsync(entry.Id)).ReturnsAsync(entry);

        Assert.That(async () => await _sut.GetWaitlistEntry(entry.Id), Throws.TypeOf<ForbiddenException>());
    }

    [Test]
    public void LeaveWaitlist_WhenEntryIsMissing_ThrowsNotFound()
    {
        var entryId = Guid.NewGuid();
        _waitlist.Setup(x => x.GetByIdAsync(entryId)).ReturnsAsync((WaitlistEntry?)null);

        Assert.That(async () => await _sut.LeaveWaitlist(entryId), Throws.TypeOf<NotFoundException>());
    }

    [Test]
    public void LeaveWaitlist_WhenOwnedByAnotherUser_ThrowsForbidden()
    {
        var entry = Entry(Guid.NewGuid());
        _waitlist.Setup(x => x.GetByIdAsync(entry.Id)).ReturnsAsync(entry);

        Assert.That(async () => await _sut.LeaveWaitlist(entry.Id), Throws.TypeOf<ForbiddenException>());
        _waitlist.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<WaitlistStatus>()), Times.Never);
    }

    [Test]
    public async Task LeaveWaitlist_WhenAlreadyCancelled_IsIdempotent()
    {
        var entry = Entry(status: WaitlistStatus.Cancelled);
        _waitlist.Setup(x => x.GetByIdAsync(entry.Id)).ReturnsAsync(entry);

        await _sut.LeaveWaitlist(entry.Id);

        _waitlist.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<WaitlistStatus>()), Times.Never);
    }

    [Test]
    public void LeaveWaitlist_WhenEntryIsNotWaitingOrCancelled_ThrowsBadRequest()
    {
        var entry = Entry(status: WaitlistStatus.Fulfilled);
        _waitlist.Setup(x => x.GetByIdAsync(entry.Id)).ReturnsAsync(entry);

        Assert.That(async () => await _sut.LeaveWaitlist(entry.Id), Throws.TypeOf<BadRequestException>());
        _waitlist.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<WaitlistStatus>()), Times.Never);
    }

    [Test]
    public async Task LeaveWaitlist_WhenWaiting_ChangesStatusToCancelled()
    {
        var entry = Entry();
        _waitlist.Setup(x => x.GetByIdAsync(entry.Id)).ReturnsAsync(entry);

        await _sut.LeaveWaitlist(entry.Id);

        _waitlist.Verify(x => x.UpdateStatusAsync(entry.Id, WaitlistStatus.Cancelled), Times.Once);
    }

    [Test]
    public async Task ProcessCancelledBooking_WhenBookingIsMissing_DoesNothing()
    {
        var bookingId = Guid.NewGuid();
        _bookings.Setup(x => x.GetByIdAsync(bookingId)).ReturnsAsync((Booking?)null);

        await _sut.ProcessCancelledBookingAsync(bookingId);

        _resources.Verify(x => x.GetByIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public async Task ProcessCancelledBooking_WhenBookingIsStillActive_DoesNothing()
    {
        var booking = Booking(BookingStatus.Pending);
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        await _sut.ProcessCancelledBookingAsync(booking.Id);

        _resources.Verify(x => x.GetByIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public async Task ProcessCancelledBooking_WhenResourceIsMissing_DoesNothing()
    {
        var booking = Booking(BookingStatus.Cancelled);
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);
        _resources.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync((BookableResource?)null);

        await _sut.ProcessCancelledBookingAsync(booking.Id);

        _waitlist.Verify(x => x.GetWaitingCandidatesAsync(
            It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>()), Times.Never);
    }

    [Test]
    public async Task ProcessCancelledBooking_WhenThereAreNoCandidates_DoesNothing()
    {
        var booking = Booking(BookingStatus.AutoCancelled);
        ConfigureCancelledBooking(booking, []);

        await _sut.ProcessCancelledBookingAsync(booking.Id);

        _waitlist.Verify(x => x.TryMarkAsFulfilledAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public async Task ProcessCancelledBooking_WhenCandidateSlotHasExpired_MarksEntryExpired()
    {
        var booking = Booking(BookingStatus.Cancelled);
        var candidate = Entry(from: DateTimeOffset.UtcNow.AddMinutes(-1));
        ConfigureCancelledBooking(booking, [candidate]);

        await _sut.ProcessCancelledBookingAsync(booking.Id);

        _waitlist.Verify(x => x.UpdateStatusAsync(candidate.Id, WaitlistStatus.Expired), Times.Once);
        _bookings.Verify(x => x.AddAsync(It.IsAny<Booking>()), Times.Never);
    }

    [Test]
    public async Task ProcessCancelledBooking_WhenLockCannotBeAcquired_SkipsCandidate()
    {
        var booking = Booking(BookingStatus.Cancelled);
        var candidate = Entry();
        ConfigureCancelledBooking(booking, [candidate]);
        _leaseLock.Setup(x => x.TryAcquireWithWaitAsync(
                It.IsAny<string>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await _sut.ProcessCancelledBookingAsync(booking.Id);

        _bookings.Verify(x => x.AddAsync(It.IsAny<Booking>()), Times.Never);
        _leaseLock.Verify(x => x.ReleaseAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ProcessCancelledBooking_WhenCandidateSlotWasTaken_SkipsCandidate()
    {
        var booking = Booking(BookingStatus.Cancelled);
        var candidate = Entry();
        ConfigureCancelledBooking(booking, [candidate]);
        _bookings.Setup(x => x.GetByTimeSpanAsync(candidate.ResourceId, candidate.From, candidate.To))
            .ReturnsAsync(Booking(BookingStatus.Confirmed));

        await _sut.ProcessCancelledBookingAsync(booking.Id);

        _waitlist.Verify(x => x.TryMarkAsFulfilledAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        _bookings.Verify(x => x.AddAsync(It.IsAny<Booking>()), Times.Never);
        _leaseLock.Verify(x => x.ReleaseAsync($"booking:resource:{candidate.ResourceId}", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ProcessCancelledBooking_WhenCandidateWasClaimed_CreatesBookingAndPublishesEvents()
    {
        var booking = Booking(BookingStatus.AutoCancelled);
        var candidate = Entry();
        ConfigureCancelledBooking(booking, [candidate]);
        _bookings.Setup(x => x.GetByTimeSpanAsync(candidate.ResourceId, candidate.From, candidate.To))
            .ReturnsAsync((Booking?)null);
        _waitlist.Setup(x => x.TryMarkAsFulfilledAsync(candidate.Id, It.IsAny<Guid>())).ReturnsAsync(true);

        await _sut.ProcessCancelledBookingAsync(booking.Id);

        _waitlist.Verify(x => x.TryMarkAsFulfilledAsync(candidate.Id, It.IsAny<Guid>()), Times.Once);
        _bookings.Verify(x => x.AddAsync(It.Is<Booking>(created =>
            created.ResourceId == candidate.ResourceId &&
            created.UserId == candidate.UserId &&
            created.From == candidate.From &&
            created.To == candidate.To &&
            created.Status == BookingStatus.Pending)), Times.Once);
        _leaseLock.Verify(x => x.ReleaseAsync($"booking:resource:{candidate.ResourceId}", It.IsAny<CancellationToken>()), Times.Once);
        _publisher.Verify(x => x.Publish(It.IsAny<BookingCreatedEvent>(), It.IsAny<CancellationToken>()), Times.Once);
        _publisher.Verify(x => x.Publish(It.IsAny<WaitlistBookingCreatedEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ProcessCancelledBooking_WhenCandidateClaimWasLost_DoesNotCreateBooking()
    {
        var booking = Booking(BookingStatus.Cancelled);
        var candidate = Entry();
        ConfigureCancelledBooking(booking, [candidate]);
        _bookings.Setup(x => x.GetByTimeSpanAsync(candidate.ResourceId, candidate.From, candidate.To))
            .ReturnsAsync((Booking?)null);
        _waitlist.Setup(x => x.TryMarkAsFulfilledAsync(candidate.Id, It.IsAny<Guid>())).ReturnsAsync(false);

        await _sut.ProcessCancelledBookingAsync(booking.Id);

        _bookings.Verify(x => x.AddAsync(It.IsAny<Booking>()), Times.Never);
        _leaseLock.Verify(x => x.ReleaseAsync($"booking:resource:{candidate.ResourceId}", It.IsAny<CancellationToken>()), Times.Once);
        _publisher.Verify(x => x.Publish(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public void ProcessCancelledBooking_WhenCancelled_PropagatesCancellation()
    {
        var booking = Booking(BookingStatus.Cancelled);
        ConfigureCancelledBooking(booking, [Entry()]);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(
            async () => await _sut.ProcessCancelledBookingAsync(booking.Id, cancellation.Token),
            Throws.TypeOf<OperationCanceledException>());
    }

    private void ConfigureResourceAndNoBooking(DateTimeOffset from)
    {
        _resources.Setup(x => x.GetByIdAsync(_resourceId))
            .ReturnsAsync(new BookableResource(_userId, "Room A"));
        _bookings.Setup(x => x.GetByTimeSpanAsync(_resourceId, from, from.AddHours(1)))
            .ReturnsAsync((Booking?)null);
    }

    private void ConfigureResourceAndOverlappingBooking(DateTimeOffset from)
    {
        _resources.Setup(x => x.GetByIdAsync(_resourceId))
            .ReturnsAsync(new BookableResource(_userId, "Room A"));
        _bookings.Setup(x => x.GetByTimeSpanAsync(_resourceId, from, from.AddHours(1)))
            .ReturnsAsync(Booking(BookingStatus.Pending));
    }

    private void ConfigureCancelledBooking(Booking booking, IReadOnlyList<WaitlistEntry> candidates)
    {
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);
        _resources.Setup(x => x.GetByIdAsync(booking.ResourceId))
            .ReturnsAsync(new BookableResource(_userId, "Room A"));
        _waitlist.Setup(x => x.GetWaitingCandidatesAsync(
                booking.ResourceId, booking.From, booking.To))
            .ReturnsAsync(candidates);
    }

    private DateTimeOffset FutureStart() => DateTimeOffset.UtcNow.AddHours(2);

    private WaitlistEntry Entry(
        Guid? userId = null,
        WaitlistStatus status = WaitlistStatus.Waiting,
        DateTimeOffset? from = null)
    {
        var startsAt = from ?? FutureStart();
        return new WaitlistEntry(
            Guid.NewGuid(),
            _resourceId,
            userId ?? _userId,
            startsAt,
            startsAt.AddHours(1),
            DateTimeOffset.UtcNow,
            status,
            null);
    }

    private Booking Booking(BookingStatus status)
    {
        var from = FutureStart();
        return new Booking(Guid.NewGuid(), _resourceId, _userId, from, from.AddHours(1), status);
    }
}