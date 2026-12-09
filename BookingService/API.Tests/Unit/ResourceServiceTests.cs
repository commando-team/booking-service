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

namespace API.Tests.Unit;

[TestFixture]
public class ResourceServiceTests
{
    private Mock<IResourceRepository> _resources = null!;
    private Mock<IBookingRepository> _bookings = null!;
    private Mock<IWaitlistRepository> _waitlist = null!;
    private Mock<ICurrentUserService> _currentUser = null!;
    private Mock<IPublishEndpoint> _publisher = null!;
    private ResourceService _sut = null!;
    private readonly Guid _userId = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _resources = new Mock<IResourceRepository>();
        _bookings = new Mock<IBookingRepository>();
        _waitlist = new Mock<IWaitlistRepository>();
        _currentUser = new Mock<ICurrentUserService>();
        _publisher = new Mock<IPublishEndpoint>();
        _currentUser.SetupGet(x => x.UserId).Returns(_userId);
        _bookings.Setup(x => x.GetActiveByResourceIdAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>()))
            .ReturnsAsync([]);
        _publisher.Setup(x => x.Publish(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _sut = new ResourceService(
            _resources.Object,
            _bookings.Object,
            _waitlist.Object,
            _currentUser.Object,
            _publisher.Object,
            NullLogger<ResourceService>.Instance);
    }

    [TestCase("")]
    [TestCase(" ")]
    public void CreateResource_WhenNameIsBlank_ThrowsBadRequest(string name)
    {
        Assert.That(
            async () => await _sut.CreateResource(name),
            Throws.TypeOf<BadRequestException>());

        _resources.Verify(x => x.AddAsync(It.IsAny<BookableResource>()), Times.Never);
    }

    [Test]
    public async Task CreateResource_TrimsNameAndStoresCurrentOwner()
    {
        BookableResource? created = null;
        _resources.Setup(x => x.AddAsync(It.IsAny<BookableResource>()))
            .Callback<BookableResource>(resource => created = resource)
            .Returns(Task.CompletedTask);

        var id = await _sut.CreateResource("  Meeting room  ");

        Assert.That(id, Is.Not.EqualTo(Guid.Empty));
        Assert.That(created, Is.Not.Null);
        Assert.That(created!.Name, Is.EqualTo("Meeting room"));
        Assert.That(created.OwnerId, Is.EqualTo(_userId));
    }

    [Test]
    public void UpdateResource_WhenOwnerDoesNotMatch_ThrowsForbidden()
    {
        var resource = new BookableResource(Guid.NewGuid(), Guid.NewGuid(), "Room A");
        _resources.Setup(x => x.GetByIdAsync(resource.Id)).ReturnsAsync(resource);

        Assert.That(
            async () => await _sut.UpdateResource(resource.Id, "Room B"),
            Throws.TypeOf<ForbiddenException>());

        _resources.Verify(x => x.UpdateAsync(It.IsAny<BookableResource>()), Times.Never);
    }

    [Test]
    public async Task GetResources_ReturnsBookedSlotsAndPagingMetadata()
    {
        var resource = new BookableResource(_userId, "Room A");
        _resources.Setup(x => x.GetPagedAsync("room", null, 1, 10))
            .ReturnsAsync(([resource], 1));
        _bookings.Setup(x => x.GetActiveBookingsByResourceIdsAsync(
                It.Is<IEnumerable<Guid>>(ids => ids.Single() == resource.Id),
                It.IsAny<DateTimeOffset>(),
                It.IsAny<DateTimeOffset>()))
            .ReturnsAsync([
                new API.Entities.Booking(
                    resource.Id,
                    _userId,
                    DateTimeOffset.UtcNow.AddHours(1),
                    DateTimeOffset.UtcNow.AddHours(2))
            ]);

        var result = await _sut.GetResources(new API.Dto.Resource.GetResourcesFilterQuery
        {
            Search = "room",
            Page = 1,
            PageSize = 10
        });

        Assert.That(result.TotalCount, Is.EqualTo(1));
        Assert.That(result.TotalPages, Is.EqualTo(1));
        Assert.That(result.Items.Single().BookedSlots, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task GetResources_WhenPageIsEmpty_ReturnsEmptyResultWithoutQueryingBookings()
    {
        _resources.Setup(x => x.GetPagedAsync(null, null, 1, 10))
            .ReturnsAsync(((IReadOnlyList<BookableResource>)Array.Empty<BookableResource>(), 0L));

        var result = await _sut.GetResources(new API.Dto.Resource.GetResourcesFilterQuery
        {
            Page = 1,
            PageSize = 10
        });

        Assert.That(result.Items, Is.Empty);
        Assert.That(result.TotalCount, Is.Zero);
        Assert.That(result.TotalPages, Is.Zero);
        _bookings.Verify(x => x.GetActiveBookingsByResourceIdsAsync(
            It.IsAny<IEnumerable<Guid>>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>()), Times.Never);
    }

    [Test]
    public async Task GetResource_ReturnsResourceWithActiveSlots()
    {
        var resource = new BookableResource(_userId, "Room A");
        var booking = new API.Entities.Booking(
            resource.Id, _userId, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));
        _resources.Setup(x => x.GetByIdAsync(resource.Id)).ReturnsAsync(resource);
        _bookings.Setup(x => x.GetActiveBookingsByResourceIdsAsync(
                It.Is<IEnumerable<Guid>>(ids => ids.Single() == resource.Id),
                It.IsAny<DateTimeOffset>(),
                It.IsAny<DateTimeOffset>()))
            .ReturnsAsync([booking]);

        var result = await _sut.GetResource(resource.Id);

        Assert.That(result.Id, Is.EqualTo(resource.Id));
        Assert.That(result.Name, Is.EqualTo(resource.Name));
        Assert.That(result.BookedSlots, Has.Count.EqualTo(1));
        Assert.That(result.BookedSlots[0].BookingId, Is.EqualTo(booking.Id));
    }

    [Test]
    public void GetResource_WhenResourceDoesNotExist_ThrowsNotFound()
    {
        _resources.Setup(x => x.GetByIdAsync(_userId)).ReturnsAsync((BookableResource?)null);

        Assert.That(async () => await _sut.GetResource(_userId), Throws.TypeOf<NotFoundException>());
        _bookings.Verify(x => x.GetActiveBookingsByResourceIdsAsync(
            It.IsAny<IEnumerable<Guid>>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>()), Times.Never);
    }

    [Test]
    public async Task UpdateResource_WhenOwned_UpdatesTrimmedName()
    {
        var resource = new BookableResource(_userId, "Room A");
        _resources.Setup(x => x.GetByIdAsync(resource.Id)).ReturnsAsync(resource);

        await _sut.UpdateResource(resource.Id, "  Room B  ");

        Assert.That(resource.Name, Is.EqualTo("Room B"));
        _resources.Verify(x => x.UpdateAsync(resource), Times.Once);
    }

    [Test]
    public void UpdateResource_WhenNameIsBlank_ThrowsBadRequestBeforeLookup()
    {
        Assert.That(async () => await _sut.UpdateResource(_userId, " "), Throws.TypeOf<BadRequestException>());
        _resources.Verify(x => x.GetByIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public void UpdateResource_WhenResourceDoesNotExist_ThrowsNotFound()
    {
        _resources.Setup(x => x.GetByIdAsync(_userId)).ReturnsAsync((BookableResource?)null);

        Assert.That(async () => await _sut.UpdateResource(_userId, "Room B"), Throws.TypeOf<NotFoundException>());
    }

    [Test]
    public void DeleteResource_WhenResourceDoesNotExist_ThrowsNotFound()
    {
        _resources.Setup(x => x.GetByIdAsync(_userId)).ReturnsAsync((BookableResource?)null);

        Assert.That(async () => await _sut.DeleteResource(_userId), Throws.TypeOf<NotFoundException>());
        _resources.Verify(x => x.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public void DeleteResource_WhenOwnedByAnotherUser_ThrowsForbidden()
    {
        var resource = new BookableResource(Guid.NewGuid(), "Room A");
        _resources.Setup(x => x.GetByIdAsync(resource.Id)).ReturnsAsync(resource);

        Assert.That(async () => await _sut.DeleteResource(resource.Id), Throws.TypeOf<ForbiddenException>());
        _resources.Verify(x => x.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public async Task DeleteResource_WhenOwned_DeletesIt()
    {
        var resource = new BookableResource(_userId, "Room A");
        _resources.Setup(x => x.GetByIdAsync(resource.Id)).ReturnsAsync(resource);

        await _sut.DeleteResource(resource.Id);

        _resources.Verify(x => x.DeleteAsync(resource.Id), Times.Once);
        _waitlist.Verify(x => x.CancelAllWaitingByResourceIdAsync(resource.Id), Times.Once);
        _bookings.Verify(x => x.CancelActiveByResourceIdAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>()), Times.Never);
        _publisher.Verify(x => x.Publish(It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task DeleteResource_WhenOwnedAndHasActiveBookings_CancelsBookingsWaitlistAndPublishesEvents()
    {
        var resource = new BookableResource(_userId, "Room A");
        var booking1 = new API.Entities.Booking(resource.Id, _userId, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));
        var booking2 = new API.Entities.Booking(resource.Id, Guid.NewGuid(), DateTimeOffset.UtcNow.AddHours(3), DateTimeOffset.UtcNow.AddHours(4));
        _resources.Setup(x => x.GetByIdAsync(resource.Id)).ReturnsAsync(resource);
        _bookings.Setup(x => x.GetActiveByResourceIdAsync(resource.Id, It.IsAny<DateTimeOffset>()))
            .ReturnsAsync([booking1, booking2]);

        await _sut.DeleteResource(resource.Id);

        _resources.Verify(x => x.DeleteAsync(resource.Id), Times.Once);
        _waitlist.Verify(x => x.CancelAllWaitingByResourceIdAsync(resource.Id), Times.Once);
        _bookings.Verify(x => x.CancelActiveByResourceIdAsync(resource.Id, It.IsAny<DateTimeOffset>()), Times.Once);
        _publisher.Verify(x => x.Publish(It.IsAny<BookingCancelledEvent>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        _publisher.Verify(x => x.Publish(
            It.Is<BookingStatusChangedEvent>(e => e.Status == BookingStatus.Cancelled),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}