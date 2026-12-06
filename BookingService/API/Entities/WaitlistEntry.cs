using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using Shared.Enums;

namespace API.Entities;

public class WaitlistEntry
{
    [BsonId]
    public Guid Id { get; private set; }

    public Guid ResourceId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTimeOffset From { get; private set; }
    public DateTimeOffset To { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    [BsonRepresentation(BsonType.String)]
    public WaitlistStatus Status { get; private set; }

    public Guid? FulfilledBookingId { get; private set; }

    [BsonConstructor]
    public WaitlistEntry(
        Guid id,
        Guid resourceId,
        Guid userId,
        DateTimeOffset from,
        DateTimeOffset to,
        DateTimeOffset createdAt,
        WaitlistStatus status,
        Guid? fulfilledBookingId)
    {
        Id = id;
        ResourceId = resourceId;
        UserId = userId;
        From = from;
        To = to;
        CreatedAt = createdAt;
        Status = status;
        FulfilledBookingId = fulfilledBookingId;
    }

    public WaitlistEntry(Guid resourceId, Guid userId, DateTimeOffset from, DateTimeOffset to)
        : this(Guid.NewGuid(), resourceId, userId, from, to, DateTimeOffset.UtcNow, WaitlistStatus.Waiting, null)
    {
    }
}