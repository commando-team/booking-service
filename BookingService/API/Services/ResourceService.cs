using API.Dto.Common;
using API.Dto.Resource;
using API.Entities;
using API.Exceptions;
using API.Interfaces;
using API.Repositories;
using API.Telemetry;
using MassTransit;
using Shared.Enums;
using Shared.Events;

namespace API.Services;

public class ResourceService(
    IResourceRepository resourceRepository,
    IBookingRepository bookingRepository,
    IWaitlistRepository waitlistRepository,
    ICurrentUserService currentUserService,
    IPublishEndpoint publishEndpoint,
    ILogger<ResourceService> logger
) : IResourceService
{
    public async Task<PagedResult<GetResourceResponse>> GetResources(GetResourcesFilterQuery filter)
    {
        var (resources, totalCount) = await resourceRepository.GetPagedAsync(
            filter.Search,
            filter.OwnerId,
            filter.Page,
            filter.PageSize);

        if (resources.Count == 0)
        {
            return new PagedResult<GetResourceResponse>([], filter.Page, filter.PageSize, totalCount, 0);
        }

        var now = DateTimeOffset.UtcNow;
        var weekAhead = now.AddDays(7);

        var resourceIds = resources.Select(r => r.Id).ToList();
        var activeBookings = await bookingRepository.GetActiveBookingsByResourceIdsAsync(resourceIds, now, weekAhead);

        var bookingsGrouped = activeBookings
            .GroupBy(b => b.ResourceId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(b => new BookedTimeSlotResponse(b.Id, b.From, b.To)).ToList()
            );

        var items = resources.Select(r => new GetResourceResponse(
            r.Id,
            r.Name,
            r.OwnerId,
            bookingsGrouped.TryGetValue(r.Id, out var slots) ? slots : []
        )).ToList();

        var totalPages = (int)Math.Ceiling((double)totalCount / filter.PageSize);

        return new PagedResult<GetResourceResponse>(items, filter.Page, filter.PageSize, totalCount, totalPages);
    }

    public async Task<GetResourceResponse> GetResource(Guid resourceId)
    {
        var resource = await resourceRepository.GetByIdAsync(resourceId);
        if (resource is null)
            throw new NotFoundException($"Resource with ID {resourceId} was not found.");

        var now = DateTimeOffset.UtcNow;
        var weekAhead = now.AddDays(7);

        var bookings = await bookingRepository.GetActiveBookingsByResourceIdsAsync([resourceId], now, weekAhead);
        var slots = bookings.Select(b => new BookedTimeSlotResponse(b.Id, b.From, b.To)).ToList();

        return new GetResourceResponse(resource.Id, resource.Name, resource.OwnerId, slots);
    }

    public async Task<Guid> CreateResource(string name)
    {
        ValidateName(name);

        var resource = new BookableResource(currentUserService.UserId, name.Trim());
        await resourceRepository.AddAsync(resource);

        logger.LogInformation("Resource {ResourceId} ('{ResourceName}') created by user {UserId}", resource.Id, resource.Name, currentUserService.UserId);

        return resource.Id;
    }

    public async Task UpdateResource(Guid resourceId, string name)
    {
        ValidateName(name);

        var resource = await resourceRepository.GetByIdAsync(resourceId);
        if (resource is null)
            throw new NotFoundException($"Resource with ID {resourceId} was not found.");

        if (resource.OwnerId != currentUserService.UserId)
        {
            logger.LogWarning("User {UserId} attempted to update someone else's resource {ResourceId}", currentUserService.UserId, resourceId);
            throw new ForbiddenException("You are not authorized to update this resource.");
        }

        resource.Update(name.Trim());
        await resourceRepository.UpdateAsync(resource);

        logger.LogInformation("Resource {ResourceId} updated to '{ResourceName}' by user {UserId}", resourceId, resource.Name, currentUserService.UserId);
    }

    public async Task DeleteResource(Guid resourceId)
    {
        var resource = await resourceRepository.GetByIdAsync(resourceId);
        if (resource is null)
            throw new NotFoundException($"Resource with ID {resourceId} was not found.");

        if (resource.OwnerId != currentUserService.UserId)
        {
            logger.LogWarning("User {UserId} attempted to delete someone else's resource {ResourceId}", currentUserService.UserId, resourceId);
            throw new ForbiddenException("You are not authorized to delete this resource.");
        }

        await resourceRepository.DeleteAsync(resourceId);
        await waitlistRepository.CancelAllWaitingByResourceIdAsync(resourceId);

        var now = DateTimeOffset.UtcNow;
        var activeBookings = await bookingRepository.GetActiveByResourceIdAsync(resourceId, now);

        if (activeBookings.Count > 0)
        {
            await bookingRepository.CancelActiveByResourceIdAsync(resourceId, now);

            foreach (var booking in activeBookings)
            {
                BookingMetrics.BookingCancelledByResourceDeletion();

                await publishEndpoint.Publish(new BookingCancelledEvent(
                    booking.Id,
                    booking.ResourceId,
                    booking.UserId,
                    booking.From,
                    booking.To,
                    now)
                );

                await publishEndpoint.Publish(new BookingStatusChangedEvent(
                    booking.Id,
                    booking.ResourceId,
                    booking.UserId,
                    BookingStatus.Cancelled,
                    now)
                );
            }
        }

        logger.LogInformation(
            "Resource {ResourceId} deleted by user {UserId}. Cancelled {BookingCount} active booking(s).",
            resourceId, currentUserService.UserId, activeBookings.Count);
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new BadRequestException("Resource name cannot be empty.");
    }
}