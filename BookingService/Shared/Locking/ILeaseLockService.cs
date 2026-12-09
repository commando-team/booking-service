namespace Shared.Locking;

public interface ILeaseLockService
{
    Task<bool> TryAcquireAsync(string lockKey, TimeSpan duration, CancellationToken ct = default);

    Task<bool> TryAcquireWithWaitAsync(
        string lockKey,
        TimeSpan duration,
        TimeSpan timeout,
        CancellationToken ct = default);

    Task ReleaseAsync(string lockKey, CancellationToken ct = default);
}