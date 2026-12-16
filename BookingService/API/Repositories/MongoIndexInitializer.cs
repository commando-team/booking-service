using API.Entities;
using MongoDB.Driver;

namespace API.Repositories;

public class MongoIndexInitializer(IMongoDatabase db, ILogger<MongoIndexInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var users = db.GetCollection<User>("users");
        await users.Indexes.CreateOneAsync(
            new CreateIndexModel<User>(
                Builders<User>.IndexKeys.Ascending(u => u.Username),
                new CreateIndexOptions
                {
                    Name = "ux_users_username",
                    Unique = true
                }),
            cancellationToken: cancellationToken);

        var resources = db.GetCollection<BookableResource>("resources");
        await resources.Indexes.CreateOneAsync(
            new CreateIndexModel<BookableResource>(
                Builders<BookableResource>.IndexKeys.Ascending(r => r.OwnerId),
                new CreateIndexOptions
                {
                    Name = "ix_resources_owner_id"
                }),
            cancellationToken: cancellationToken);

        var bookings = db.GetCollection<Booking>("bookings");
        await bookings.Indexes.CreateManyAsync(
            [
                new CreateIndexModel<Booking>(
                    Builders<Booking>.IndexKeys
                        .Ascending(b => b.UserId)
                        .Descending(b => b.From),
                    new CreateIndexOptions
                    {
                        Name = "ix_bookings_user_from"
                    }),
                new CreateIndexModel<Booking>(
                    Builders<Booking>.IndexKeys
                        .Ascending(b => b.ResourceId)
                        .Ascending(b => b.Status)
                        .Ascending(b => b.From)
                        .Ascending(b => b.To),
                    new CreateIndexOptions
                    {
                        Name = "ix_bookings_resource_status_range"
                    }),
                new CreateIndexModel<Booking>(
                    Builders<Booking>.IndexKeys
                        .Ascending(b => b.Status)
                        .Ascending(b => b.From),
                    new CreateIndexOptions
                    {
                        Name = "ix_bookings_status_from"
                    })
            ],
            cancellationToken);

        var waitlist = db.GetCollection<WaitlistEntry>("waitlist");
        await waitlist.Indexes.CreateManyAsync(
            [
                new CreateIndexModel<WaitlistEntry>(
                    Builders<WaitlistEntry>.IndexKeys
                        .Ascending(w => w.UserId)
                        .Descending(w => w.CreatedAt),
                    new CreateIndexOptions
                    {
                        Name = "ix_waitlist_user_created"
                    }),
                new CreateIndexModel<WaitlistEntry>(
                    Builders<WaitlistEntry>.IndexKeys
                        .Ascending(w => w.ResourceId)
                        .Ascending(w => w.Status)
                        .Ascending(w => w.From)
                        .Ascending(w => w.To)
                        .Ascending(w => w.CreatedAt),
                    new CreateIndexOptions
                    {
                        Name = "ix_waitlist_resource_status_range_created"
                    })
            ],
            cancellationToken);

        logger.LogInformation("MongoDB indexes ensured.");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}