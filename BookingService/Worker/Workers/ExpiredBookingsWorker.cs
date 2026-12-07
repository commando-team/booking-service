using System.Diagnostics;
using MassTransit;
using MongoDB.Driver;
using Shared.Enums;
using Shared.Events;
using Worker.Entities;
using Worker.Services;
using Worker.Telemetry;

namespace Worker.Workers;

public class ExpiredBookingsWorker : BackgroundService
{
    public const string ActivitySourceName = "BookingService.Worker";
    private const string LockKey = "expired-bookings-processor";
    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    private readonly IMongoCollection<Booking> _bookingsCollection;
    private readonly ILeaseLockService _leaseLock;
    private readonly IServiceProvider _serviceProvider;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ExpiredBookingsWorker> _logger;

    public ExpiredBookingsWorker(
        IMongoDatabase database,
        ILeaseLockService leaseLock,
        IServiceProvider serviceProvider,
        IConfiguration configuration,
        ILogger<ExpiredBookingsWorker> logger)
    {
        _bookingsCollection = database.GetCollection<Booking>("bookings");
        _leaseLock = leaseLock;
        _serviceProvider = serviceProvider;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = _configuration.GetValue("Worker:ScanIntervalSeconds", 30);
        var leaseDurationSeconds = _configuration.GetValue("Worker:LeaseDurationSeconds", 45);
        var cancelThresholdMinutes = _configuration.GetValue("Worker:ExpirationMinutes", 15);

        _logger.LogInformation(
            "ExpiredBookingsWorker started. Interval: {Interval}s, Cancel threshold: {Threshold}m before booking start.",
            intervalSeconds, cancelThresholdMinutes);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds));

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            var stopwatch = Stopwatch.StartNew();
            var outcomeRecorded = false;

            try
            {
                await RefreshPendingBookingsAsync(stoppingToken);

                var acquired = await _leaseLock.TryAcquireAsync(
                    LockKey,
                    TimeSpan.FromSeconds(leaseDurationSeconds),
                    stoppingToken);

                if (!acquired)
                {
                    WorkerMetrics.ScanSkipped();
                    outcomeRecorded = true;
                    continue;
                }

                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var publishEndpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();

                    await ProcessExpiredBookingsAsync(cancelThresholdMinutes, publishEndpoint, stoppingToken);
                    WorkerMetrics.ScanCompleted(stopwatch.Elapsed);
                    outcomeRecorded = true;
                }
                finally
                {
                    await _leaseLock.ReleaseAsync(LockKey, stoppingToken);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                if (!outcomeRecorded)
                    WorkerMetrics.ScanFailed(stopwatch.Elapsed);

                _logger.LogError(ex, "Error occurred during expired bookings scan.");
            }
        }
    }

    private async Task RefreshPendingBookingsAsync(CancellationToken ct)
    {
        try
        {
            var pending = await _bookingsCollection.CountDocumentsAsync(
                Builders<Booking>.Filter.Eq(b => b.Status, BookingStatus.Pending),
                cancellationToken: ct);

            WorkerMetrics.SetPendingBookings(pending);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Error counting waiting bookings for metrics");
        }
    }

    private async Task ProcessExpiredBookingsAsync(
        int cancelThresholdMinutes,
        IPublishEndpoint publishEndpoint,
        CancellationToken ct)
    {
        var threshold = DateTimeOffset.UtcNow.AddMinutes(cancelThresholdMinutes);

        var filter = Builders<Booking>.Filter.And(
            Builders<Booking>.Filter.Eq(b => b.Status, BookingStatus.Pending),
            Builders<Booking>.Filter.Lte(b => b.From, threshold)
        );

        var expiredBookings = await _bookingsCollection.Find(filter).ToListAsync(ct);

        if (expiredBookings.Count == 0)
        {
            return;
        }

        _logger.LogInformation(
            "Found {Count} unconfirmed booking(s) starting soon (within {Minutes} mins) or already started.",
            expiredBookings.Count, cancelThresholdMinutes);

        foreach (var booking in expiredBookings)
        {
            using var activity = ActivitySource.StartActivity("AutoCancelExpiredBooking");
            activity?.SetTag("booking.id", booking.Id.ToString());
            activity?.SetTag("resource.id", booking.ResourceId.ToString());

            var updateFilter = Builders<Booking>.Filter.And(
                Builders<Booking>.Filter.Eq(b => b.Id, booking.Id),
                Builders<Booking>.Filter.Eq(b => b.Status, BookingStatus.Pending)
            );

            var update = Builders<Booking>.Update.Set(b => b.Status, BookingStatus.AutoCancelled);
            var updateResult = await _bookingsCollection.UpdateOneAsync(updateFilter, update, cancellationToken: ct);

            if (updateResult.ModifiedCount > 0)
            {
                WorkerMetrics.BookingAutoCancelled();
                var now = DateTimeOffset.UtcNow;

                await publishEndpoint.Publish(new BookingStatusChangedEvent(
                    booking.Id,
                    booking.ResourceId,
                    booking.UserId,
                    BookingStatus.AutoCancelled,
                    now), ct);

                await publishEndpoint.Publish(new BookingCancelledEvent(
                    booking.Id,
                    booking.ResourceId,
                    booking.UserId,
                    booking.From,
                    booking.To,
                    now), ct);

                _logger.LogInformation(
                    "Booking {BookingId} auto-cancelled because it wasn't confirmed {Minutes} minutes before start. Slot freed.",
                    booking.Id, cancelThresholdMinutes);
            }
        }
    }
}