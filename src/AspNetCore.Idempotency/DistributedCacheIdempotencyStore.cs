using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace AspNetCore.Idempotency;

/// <summary>
/// <see cref="IIdempotencyStore"/> on top of <see cref="IDistributedCache"/>.
/// Reservations are atomic within one process; across instances there is a small race window
/// because <see cref="IDistributedCache"/> has no "set if not exists" operation.
/// </summary>
public sealed class DistributedCacheIdempotencyStore(IDistributedCache cache) : IIdempotencyStore
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <inheritdoc />
    public async Task<IdempotencyRecord?> TryReserveAsync(string key, IdempotencyRecord inProgress, TimeSpan ttl, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var existing = await cache.GetAsync(key, ct);
            if (existing is not null)
                return JsonSerializer.Deserialize<IdempotencyRecord>(existing);

            await SetAsync(key, inProgress, ttl, ct);
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public Task CompleteAsync(string key, IdempotencyRecord completed, TimeSpan ttl, CancellationToken ct)
        => SetAsync(key, completed, ttl, ct);

    /// <inheritdoc />
    public Task ReleaseAsync(string key, CancellationToken ct) => cache.RemoveAsync(key, ct);

    private Task SetAsync(string key, IdempotencyRecord record, TimeSpan ttl, CancellationToken ct)
        => cache.SetAsync(
            key,
            JsonSerializer.SerializeToUtf8Bytes(record),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl },
            ct);
}
