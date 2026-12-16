using API.Entities;
using API.Exceptions;
using API.Interfaces;
using API.Options;
using API.Repositories;
using API.Services;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shared.Enums;
using Shared.Events;
using Shared.Locking;

namespace API.Tests.Unit;

[TestFixture]
public class BookingServiceTests
{
    private Mock<IBookingRepository> _bookings = null!;
    private Mock<IResourceRepository> _resources = null!;
    private Mock<ICurrentUserService> _currentUser = null!;
    private Mock<IPublishEndpoint> _publisher = null!;
    private Mock<ILeaseLockService> _leaseLock = null!;
    private BookingService _sut = null!;
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _resourceId = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _bookings = new Mock<IBookingRepository>();
        _resources = new Mock<IResourceRepository>();
        _currentUser = new Mock<ICurrentUserService>();
        _publisher = new Mock<IPublishEndpoint>();
        _leaseLock = new Mock<ILeaseLockService>();
        _currentUser.SetupGet(x => x.UserId).Returns(_userId);

        _leaseLock
            .Setup(x => x.TryAcquireWithWaitAsync(
                It.IsAny<string>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _leaseLock
            .Setup(x => x.ReleaseAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        _publisher
            .Setup(x => x.Publish(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        _sut = new BookingService(
            _bookings.Object,
            _resources.Object,
            _currentUser.Object,
            _publisher.Object,
            _leaseLock.Object,
            Microsoft.Extensions.Options.Options.Create(new BookingPolicyOptions()),
            NullLogger<BookingService>.Instance);
    }

    [Test]
    public void CreateBooking_WhenRangeIsInvalid_ThrowsBadRequest()
    {
        var from = DateTimeOffset.UtcNow.AddHours(2);

        Assert.That(
            async () => await _sut.CreateBooking(_resourceId, from, from),
            Throws.TypeOf<BadRequestException>());

        _resources.Verify(x => x.GetByIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public void CreateBooking_WhenStartIsInPast_ThrowsBadRequest()
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-1);

        Assert.That(
            async () => await _sut.CreateBooking(_resourceId, from, from.AddHours(1)),
            Throws.TypeOf<BadRequestException>());

        _resources.Verify(x => x.GetByIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public void CreateBooking_WhenDurationExceedsMax_ThrowsBadRequest()
    {
        var from = DateTimeOffset.UtcNow.AddHours(2);

        Assert.That(
            async () => await _sut.CreateBooking(_resourceId, from, from.AddHours(10)),
            Throws.TypeOf<BadRequestException>());
    }

    [Test]
    public void CreateBooking_WhenTooFarInAdvance_ThrowsBadRequest()
    {
        var from = DateTimeOffset.UtcNow.AddDays(20);

        Assert.That(
            async () => await _sut.CreateBooking(_resourceId, from, from.AddHours(1)),
            Throws.TypeOf<BadRequestException>());
    }

    [Test]
    public void CreateBooking_WhenUserReachedActiveLimit_ThrowsBadRequest()
    {
        _resources.Setup(x => x.GetByIdAsync(_resourceId))
            .ReturnsAsync(new BookableResource(_userId, "Room A"));
        _bookings.Setup(x => x.CountActiveByUserIdAsync(_userId, It.IsAny<DateTimeOffset>()))
            .ReturnsAsync(10);

        var from = DateTimeOffset.UtcNow.AddHours(2);

        Assert.That(
            async () => await _sut.CreateBooking(_resourceId, from, from.AddHours(1)),
            Throws.TypeOf<BadRequestException>());
    }

    [Test]
    public void CreateBooking_WhenOutsideResourceWorkingHours_ThrowsBadRequest()
    {
        var resource = new BookableResource(_userId, "Room A", workStartMinute: 9 * 60, workEndMinute: 18 * 60);
        _resources.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync(resource);

        var tomorrow = DateTimeOffset.UtcNow.Date.AddDays(1);
        var from = new DateTimeOffset(tomorrow.AddHours(7), TimeSpan.Zero);

        Assert.That(
            async () => await _sut.CreateBooking(_resourceId, from, from.AddHours(1)),
            Throws.TypeOf<BadRequestException>());
    }

    [Test]
    public void CreateBooking_WhenResourceIsMissing_ThrowsNotFound()
    {
        _resources.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync((BookableResource?)null);
        var from = DateTimeOffset.UtcNow.AddHours(2);

        Assert.That(
            async () => await _sut.CreateBooking(_resourceId, from, from.AddHours(1)),
            Throws.TypeOf<NotFoundException>());
    }

    [Test]
    public void CreateBooking_WhenLockCannotBeAcquired_ThrowsConflict()
    {
        _resources.Setup(x => x.GetByIdAsync(_resourceId))
            .ReturnsAsync(new BookableResource(_userId, "Room A"));
        _leaseLock
            .Setup(x => x.TryAcquireWithWaitAsync(
                It.IsAny<string>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var from = DateTimeOffset.UtcNow.AddHours(2);

        Assert.That(
            async () => await _sut.CreateBooking(_resourceId, from, from.AddHours(1)),
            Throws.TypeOf<ConflictException>());

        _bookings.Verify(x => x.AddAsync(It.IsAny<Booking>()), Times.Never);
        _leaseLock.Verify(x => x.ReleaseAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public void CreateBooking_WhenSlotOverlapsActiveBooking_ThrowsConflict()
    {
        _resources.Setup(x => x.GetByIdAsync(_resourceId))
            .ReturnsAsync(new BookableResource(_userId, "Room A"));
        _bookings.Setup(x => x.GetByTimeSpanAsync(
                _resourceId,
                It.IsAny<DateTimeOffset>(),
                It.IsAny<DateTimeOffset>()))
            .ReturnsAsync(new Booking(
                _resourceId,
                _userId,
                DateTimeOffset.UtcNow.AddHours(2),
                DateTimeOffset.UtcNow.AddHours(3)));

        var from = DateTimeOffset.UtcNow.AddHours(2);

        Assert.That(
            async () => await _sut.CreateBooking(_resourceId, from, from.AddHours(1)),
            Throws.TypeOf<ConflictException>());

        _bookings.Verify(x => x.AddAsync(It.IsAny<Booking>()), Times.Never);
        _leaseLock.Verify(x => x.ReleaseAsync($"booking:resource:{_resourceId}", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task CreateBooking_WhenResourceHasBuffer_ExpandsConflictCheckWindow()
    {
        var resource = new BookableResource(_userId, "Room A", bufferMinutes: 15);
        var from = DateTimeOffset.UtcNow.AddHours(2);
        var to = from.AddHours(1);
        _resources.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync(resource);
        _bookings.Setup(x => x.GetByTimeSpanAsync(
                _resourceId,
                from.AddMinutes(-15),
                to.AddMinutes(15)))
            .ReturnsAsync((Booking?)null);

        await _sut.CreateBooking(_resourceId, from, to);

        _bookings.Verify(x => x.GetByTimeSpanAsync(
            _resourceId,
            from.AddMinutes(-15),
            to.AddMinutes(15)), Times.Once);
    }

    [Test]
    public async Task CreateBooking_WhenSlotIsAvailable_PersistsAndPublishesEvent()
    {
        var resource = new BookableResource(_userId, "Room A");
        var from = DateTimeOffset.UtcNow.AddHours(2);
        Booking? created = null;
        _resources.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync(resource);
        _bookings.Setup(x => x.GetByTimeSpanAsync(_resourceId, from, from.AddHours(1)))
            .ReturnsAsync((Booking?)null);
        _bookings.Setup(x => x.AddAsync(It.IsAny<Booking>()))
            .Callback<Booking>(booking => created = booking)
            .Returns(Task.CompletedTask);

        var bookingId = await _sut.CreateBooking(_resourceId, from, from.AddHours(1));

        Assert.That(created, Is.Not.Null);
        Assert.That(bookingId, Is.EqualTo(created!.Id));
        Assert.That(created.ResourceId, Is.EqualTo(_resourceId));
        Assert.That(created.UserId, Is.EqualTo(_userId));
        Assert.That(created.Status, Is.EqualTo(BookingStatus.Pending));
        _leaseLock.Verify(x => x.ReleaseAsync($"booking:resource:{_resourceId}", It.IsAny<CancellationToken>()), Times.Once);
        _publisher.Verify(x => x.Publish(It.Is<BookingCreatedEvent>(e =>
            e.BookingId == bookingId && e.ResourceId == _resourceId && e.UserId == _userId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task CheckOutBooking_WhenConfirmedAndInProgress_UpdatesEndTimeAndPublishesEvent()
    {
        var booking = new Booking(
            Guid.NewGuid(),
            _resourceId,
            _userId,
            DateTimeOffset.UtcNow.AddMinutes(-15),
            DateTimeOffset.UtcNow.AddMinutes(45),
            BookingStatus.Confirmed);
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        await _sut.CheckOutBooking(booking.Id);

        _bookings.Verify(x => x.UpdateEndTimeAsync(booking.Id, It.IsAny<DateTimeOffset>()), Times.Once);
        _publisher.Verify(x => x.Publish(
            It.Is<BookingTimeUpdatedEvent>(e => e.BookingId == booking.Id && e.Reason == "checkout"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void CheckOutBooking_WhenNotConfirmed_ThrowsBadRequest()
    {
        var booking = new Booking(
            _resourceId,
            _userId,
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddMinutes(55));
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        Assert.That(async () => await _sut.CheckOutBooking(booking.Id), Throws.TypeOf<BadRequestException>());
    }

    [Test]
    public async Task ExtendBooking_WhenNextSlotIsFree_UpdatesEndTimeAndPublishesEvent()
    {
        var from = DateTimeOffset.UtcNow.AddHours(1);
        var to = from.AddHours(1);
        var booking = new Booking(Guid.NewGuid(), _resourceId, _userId, from, to, BookingStatus.Confirmed);
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);
        _resources.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync(new BookableResource(_userId, "Room A"));
        _bookings.Setup(x => x.GetByTimeSpanExcludingAsync(_resourceId, to, to.AddMinutes(30), booking.Id))
            .ReturnsAsync((Booking?)null);

        await _sut.ExtendBooking(booking.Id, 30);

        _bookings.Verify(x => x.UpdateEndTimeAsync(booking.Id, to.AddMinutes(30)), Times.Once);
        _publisher.Verify(x => x.Publish(
            It.Is<BookingTimeUpdatedEvent>(e =>
                e.BookingId == booking.Id &&
                e.To == to.AddMinutes(30) &&
                e.Reason == "extend"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void ExtendBooking_WhenNextSlotIsOccupied_ThrowsConflict()
    {
        var from = DateTimeOffset.UtcNow.AddHours(1);
        var to = from.AddHours(1);
        var booking = new Booking(Guid.NewGuid(), _resourceId, _userId, from, to, BookingStatus.Confirmed);
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);
        _resources.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync(new BookableResource(_userId, "Room A"));
        _bookings.Setup(x => x.GetByTimeSpanExcludingAsync(_resourceId, to, to.AddMinutes(30), booking.Id))
            .ReturnsAsync(new Booking(_resourceId, Guid.NewGuid(), to, to.AddHours(1)));

        Assert.That(async () => await _sut.ExtendBooking(booking.Id, 30), Throws.TypeOf<ConflictException>());
        _bookings.Verify(x => x.UpdateEndTimeAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>()), Times.Never);
    }

    [Test]
    public async Task GetBooking_WhenBookingExists_ReturnsIt()
    {
        var booking = new Booking(_resourceId, _userId, DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3));
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        var result = await _sut.GetBooking(booking.Id);

        Assert.That(result, Is.SameAs(booking));
    }

    [Test]
    public void GetBooking_WhenBookingDoesNotExist_ThrowsNotFound()
    {
        _bookings.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync((Booking?)null);

        Assert.That(async () => await _sut.GetBooking(_resourceId), Throws.TypeOf<NotFoundException>());
    }

    [Test]
    public async Task GetUserBookings_ReturnsRepositoryResults()
    {
        IReadOnlyList<Booking> expected =
        [
            new Booking(_resourceId, _userId, DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3))
        ];
        _bookings.Setup(x => x.GetByUserIdAsync(_userId)).ReturnsAsync(expected);

        var result = await _sut.GetUserBookings(_userId);

        Assert.That(result, Is.SameAs(expected));
    }

    [Test]
    public void ConfirmBooking_WhenBookingBelongsToAnotherUser_ThrowsForbidden()
    {
        var booking = new Booking(
            _resourceId,
            Guid.NewGuid(),
            DateTimeOffset.UtcNow.AddHours(2),
            DateTimeOffset.UtcNow.AddHours(3));
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        Assert.That(
            async () => await _sut.ConfirmBooking(booking.Id),
            Throws.TypeOf<ForbiddenException>());

        _bookings.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<BookingStatus>()), Times.Never);
    }

    [Test]
    public void ConfirmBooking_WhenBookingDoesNotExist_ThrowsNotFound()
    {
        _bookings.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync((Booking?)null);

        Assert.That(async () => await _sut.ConfirmBooking(_resourceId), Throws.TypeOf<NotFoundException>());
    }

    [TestCase(BookingStatus.Cancelled)]
    [TestCase(BookingStatus.AutoCancelled)]
    public void ConfirmBooking_WhenBookingWasCancelled_ThrowsBadRequest(BookingStatus status)
    {
        var booking = new Booking(
            Guid.NewGuid(), _resourceId, _userId,
            DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3), status);
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        Assert.That(async () => await _sut.ConfirmBooking(booking.Id), Throws.TypeOf<BadRequestException>());
        _bookings.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<BookingStatus>()), Times.Never);
    }

    [Test]
    public async Task ConfirmBooking_WhenPending_ChangesStatusAndPublishesEvent()
    {
        var booking = new Booking(
            _resourceId, _userId,
            DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3));
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        await _sut.ConfirmBooking(booking.Id);

        _bookings.Verify(x => x.UpdateStatusAsync(booking.Id, BookingStatus.Confirmed), Times.Once);
        _publisher.Verify(x => x.Publish(It.Is<BookingStatusChangedEvent>(e =>
            e.BookingId == booking.Id && e.Status == BookingStatus.Confirmed),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ConfirmBooking_WhenAlreadyConfirmed_IsIdempotent()
    {
        var booking = new Booking(
            Guid.NewGuid(),
            _resourceId,
            _userId,
            DateTimeOffset.UtcNow.AddHours(2),
            DateTimeOffset.UtcNow.AddHours(3),
            BookingStatus.Confirmed);
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        await _sut.ConfirmBooking(booking.Id);

        _bookings.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<BookingStatus>()), Times.Never);
        _publisher.Verify(x => x.Publish(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task CancelBooking_WhenOwnedByCurrentUser_ChangesStatus()
    {
        var booking = new Booking(
            _resourceId,
            _userId,
            DateTimeOffset.UtcNow.AddHours(2),
            DateTimeOffset.UtcNow.AddHours(3));
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        await _sut.CancelBooking(booking.Id);

        _bookings.Verify(x => x.UpdateStatusAsync(booking.Id, BookingStatus.Cancelled), Times.Once);
        _publisher.Verify(x => x.Publish(It.IsAny<BookingCancelledEvent>(), It.IsAny<CancellationToken>()), Times.Once);
        _publisher.Verify(x => x.Publish(It.IsAny<BookingStatusChangedEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void CancelBooking_WhenBookingDoesNotExist_ThrowsNotFound()
    {
        _bookings.Setup(x => x.GetByIdAsync(_resourceId)).ReturnsAsync((Booking?)null);

        Assert.That(async () => await _sut.CancelBooking(_resourceId), Throws.TypeOf<NotFoundException>());
    }

    [Test]
    public void CancelBooking_WhenBookingBelongsToAnotherUser_ThrowsForbidden()
    {
        var booking = new Booking(
            _resourceId, Guid.NewGuid(),
            DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3));
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        Assert.That(async () => await _sut.CancelBooking(booking.Id), Throws.TypeOf<ForbiddenException>());
        _bookings.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<BookingStatus>()), Times.Never);
    }

    [TestCase(BookingStatus.Cancelled)]
    [TestCase(BookingStatus.AutoCancelled)]
    public async Task CancelBooking_WhenAlreadyCancelled_IsIdempotent(BookingStatus status)
    {
        var booking = new Booking(
            Guid.NewGuid(), _resourceId, _userId,
            DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3), status);
        _bookings.Setup(x => x.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        await _sut.CancelBooking(booking.Id);

        _bookings.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<BookingStatus>()), Times.Never);
        _publisher.Verify(x => x.Publish(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}