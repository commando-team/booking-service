using API.Entities;
using MongoDB.Driver;
using Shared.Enums;

namespace API.Repositories;

public class BookingRepository(IMongoDatabase db) : IBookingRepository
{
    private const string CollectionName = "bookings";
    private readonly IMongoCollection<Booking> _collection = db.GetCollection<Booking>(CollectionName);

    public async Task<Booking?> GetByIdAsync(Guid bookingId)
    {
        return await _collection.Find(b => b.Id == bookingId).FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<Booking>> GetByUserIdAsync(Guid userId)
    {
        return await _collection.Find(b => b.UserId == userId)
            .SortByDescending(b => b.From)
            .ToListAsync();
    }

    public async Task<long> CountActiveByUserIdAsync(Guid userId, DateTimeOffset activeAfter)
    {
        return await _collection.CountDocumentsAsync(b =>
            b.UserId == userId &&
            b.Status != BookingStatus.Cancelled &&
            b.Status != BookingStatus.AutoCancelled &&
            b.To > activeAfter);
    }

    public async Task AddAsync(Booking booking)
    {
        await _collection.InsertOneAsync(booking);
    }

    public async Task<Booking?> GetByTimeSpanAsync(Guid resourceId, DateTimeOffset from, DateTimeOffset to)
    {
        return await _collection.Find(b =>
            b.ResourceId == resourceId &&
            b.Status != BookingStatus.Cancelled &&
            b.Status != BookingStatus.AutoCancelled &&
            b.From < to &&
            b.To > from
        ).FirstOrDefaultAsync();
    }

    public async Task<Booking?> GetByTimeSpanExcludingAsync(
        Guid resourceId,
        DateTimeOffset from,
        DateTimeOffset to,
        Guid excludeBookingId)
    {
        return await _collection.Find(b =>
            b.Id != excludeBookingId &&
            b.ResourceId == resourceId &&
            b.Status != BookingStatus.Cancelled &&
            b.Status != BookingStatus.AutoCancelled &&
            b.From < to &&
            b.To > from
        ).FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<Booking>> GetActiveBookingsByResourceIdsAsync(
        IEnumerable<Guid> resourceIds,
        DateTimeOffset from,
        DateTimeOffset to)
    {
        var builder = Builders<Booking>.Filter;
        var filter = builder.And(
            builder.In(b => b.ResourceId, resourceIds),
            builder.Ne(b => b.Status, BookingStatus.Cancelled),
            builder.Ne(b => b.Status, BookingStatus.AutoCancelled),
            builder.Lt(b => b.From, to),
            builder.Gt(b => b.To, from)
        );

        return await _collection.Find(filter)
            .SortBy(b => b.From)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<Booking>> GetActiveByResourceIdAsync(Guid resourceId, DateTimeOffset activeAfter)
    {
        return await _collection.Find(b =>
            b.ResourceId == resourceId &&
            b.Status != BookingStatus.Cancelled &&
            b.Status != BookingStatus.AutoCancelled &&
            b.To > activeAfter
        ).ToListAsync();
    }

    public async Task CancelActiveByResourceIdAsync(Guid resourceId, DateTimeOffset activeAfter)
    {
        var filter = Builders<Booking>.Filter.And(
            Builders<Booking>.Filter.Eq(b => b.ResourceId, resourceId),
            Builders<Booking>.Filter.Ne(b => b.Status, BookingStatus.Cancelled),
            Builders<Booking>.Filter.Ne(b => b.Status, BookingStatus.AutoCancelled),
            Builders<Booking>.Filter.Gt(b => b.To, activeAfter)
        );

        var update = Builders<Booking>.Update.Set(b => b.Status, BookingStatus.Cancelled);
        await _collection.UpdateManyAsync(filter, update);
    }

    public async Task UpdateStatusAsync(Guid bookingId, BookingStatus status)
    {
        var update = Builders<Booking>.Update.Set(b => b.Status, status);
        await _collection.UpdateOneAsync(b => b.Id == bookingId, update);
    }

    public async Task UpdateEndTimeAsync(Guid bookingId, DateTimeOffset newTo)
    {
        var update = Builders<Booking>.Update.Set(b => b.To, newTo);
        await _collection.UpdateOneAsync(b => b.Id == bookingId, update);
    }

    public async Task DeleteAsync(Guid bookingId)
    {
        await _collection.DeleteOneAsync(b => b.Id == bookingId);
    }
}