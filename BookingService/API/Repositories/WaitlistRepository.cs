using API.Entities;
using MongoDB.Driver;
using Shared.Enums;

namespace API.Repositories;

public class WaitlistRepository(IMongoDatabase db) : IWaitlistRepository
{
    private const string CollectionName = "waitlist";
    private readonly IMongoCollection<WaitlistEntry> _collection = db.GetCollection<WaitlistEntry>(CollectionName);

    public async Task<WaitlistEntry?> GetByIdAsync(Guid id)
    {
        return await _collection.Find(w => w.Id == id).FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<WaitlistEntry>> GetByUserIdAsync(Guid userId)
    {
        return await _collection.Find(w => w.UserId == userId)
            .SortByDescending(w => w.CreatedAt)
            .ToListAsync();
    }

    public async Task<WaitlistEntry?> GetActiveOverlappingByUserAsync(
        Guid resourceId,
        Guid userId,
        DateTimeOffset from,
        DateTimeOffset to)
    {
        return await _collection.Find(w =>
            w.ResourceId == resourceId &&
            w.UserId == userId &&
            w.Status == WaitlistStatus.Waiting &&
            w.From < to &&
            w.To > from
        ).FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<WaitlistEntry>> GetWaitingCandidatesAsync(
        Guid resourceId,
        DateTimeOffset from,
        DateTimeOffset to)
    {
        return await _collection.Find(w =>
            w.ResourceId == resourceId &&
            w.Status == WaitlistStatus.Waiting &&
            w.From < to &&
            w.To > from
        )
        .SortBy(w => w.CreatedAt)
        .ToListAsync();
    }

    public async Task AddAsync(WaitlistEntry entry)
    {
        await _collection.InsertOneAsync(entry);
    }

    public async Task UpdateStatusAsync(Guid id, WaitlistStatus status)
    {
        var update = Builders<WaitlistEntry>.Update.Set(w => w.Status, status);
        await _collection.UpdateOneAsync(w => w.Id == id, update);
    }

    public async Task CancelAllWaitingByResourceIdAsync(Guid resourceId)
    {
        var filter = Builders<WaitlistEntry>.Filter.And(
            Builders<WaitlistEntry>.Filter.Eq(w => w.ResourceId, resourceId),
            Builders<WaitlistEntry>.Filter.Eq(w => w.Status, WaitlistStatus.Waiting)
        );

        var update = Builders<WaitlistEntry>.Update.Set(w => w.Status, WaitlistStatus.Cancelled);
        await _collection.UpdateManyAsync(filter, update);
    }

    public async Task<bool> TryMarkAsFulfilledAsync(Guid id, Guid bookingId)
    {
        var filter = Builders<WaitlistEntry>.Filter.And(
            Builders<WaitlistEntry>.Filter.Eq(w => w.Id, id),
            Builders<WaitlistEntry>.Filter.Eq(w => w.Status, WaitlistStatus.Waiting)
        );

        var update = Builders<WaitlistEntry>.Update
            .Set(w => w.Status, WaitlistStatus.Fulfilled)
            .Set(w => w.FulfilledBookingId, bookingId);

        var result = await _collection.UpdateOneAsync(filter, update);
        return result.ModifiedCount > 0;
    }
}