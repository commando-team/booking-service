using System.Diagnostics.Metrics;

namespace Worker.Telemetry;

public static class WorkerMetrics
{
    public const string MeterName = "BookingService.Worker";
    private const long PendingUnknown = -1;
    private static readonly Meter Meter = new(MeterName);
    private static long _pendingBookings = PendingUnknown;

    private static readonly Histogram<double> ScanDuration = Meter.CreateHistogram<double>(
        "booking_worker.scan.duration",
        unit: "s",
        advice: new InstrumentAdvice<double>
        {
            HistogramBucketBoundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
        });

    private static readonly Counter<long> Scans = Meter.CreateCounter<long>("booking_worker.scans",
        description: "Кол-во сканов");

    private static readonly Counter<long> Cancelled = Meter.CreateCounter<long>("bookings.cancelled",
        description: "Кол-во отмененныз броней");

    private static readonly ObservableGauge<long> Pending = Meter.CreateObservableGauge("bookings.pending",
        ObservePending,
        description: "Ожидающие брони");

    public static void ScanCompleted(TimeSpan duration) => RecordScan(duration, "completed");
    public static void ScanFailed(TimeSpan duration) => RecordScan(duration, "failed");
    public static void ScanSkipped() => Scans.Add(1, new KeyValuePair<string, object?>("outcome", "skipped"));
    public static void BookingAutoCancelled() => Cancelled.Add(1, new KeyValuePair<string, object?>("reason", "auto"));
    public static void SetPendingBookings(long count) => Interlocked.Exchange(ref _pendingBookings, count);

    private static void RecordScan(TimeSpan duration, string outcome)
    {
        var tag = new KeyValuePair<string, object?>("outcome", outcome);
        Scans.Add(1, tag);
        ScanDuration.Record(duration.TotalSeconds, tag);
    }

    private static IEnumerable<Measurement<long>> ObservePending()
    {
        var value = Interlocked.Read(ref _pendingBookings);
        return value == PendingUnknown ? [] : [new Measurement<long>(value)];
    }
}
