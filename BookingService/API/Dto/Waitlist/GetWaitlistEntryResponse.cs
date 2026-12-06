using Shared.Enums;

namespace API.Dto.Waitlist;

public record GetWaitlistEntryResponse(
    Guid Id,
    Guid ResourceId,
    Guid UserId,
    DateTimeOffset From,
    DateTimeOffset To,
    DateTimeOffset CreatedAt,
    WaitlistStatus Status,
    Guid? FulfilledBookingId
);