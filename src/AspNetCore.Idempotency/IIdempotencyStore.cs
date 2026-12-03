namespace AspNetCore.Idempotency;

/// <summary>A stored idempotency entry.</summary>
public sealed record IdempotencyRecord
{
    /// <summary><c>true</c> while the first request is still executing.</summary>
    public bool InProgress { get; init; }

    /// <summary>Hash of method, path, query and body of the original request.</summary>
    public required string Fingerprint { get; init; }

    /// <summary>Status code of the stored response.</summary>
    public int StatusCode { get; init; }

    /// <summary>Content-Type of the stored response.</summary>
    public string? ContentType { get; init; }

    /// <summary>Location header of the stored response (e.g. for 201 Created).</summary>
    public string? Location { get; init; }

    /// <summary>Body of the stored response.</summary>
    public byte[] Body { get; init; } = [];
}

/// <summary>
/// Storage for idempotency records. The default implementation uses <c>IDistributedCache</c>.
/// For multiple app instances, implement this on a store with an atomic "set if not exists"
/// (e.g. Redis <c>SET NX</c>) so two instances cannot start the same key at once.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// Atomically reserves <paramref name="key"/> with an in-progress record.
    /// Returns <c>null</c> if the reservation succeeded, otherwise the existing record.
    /// </summary>
    Task<IdempotencyRecord?> TryReserveAsync(string key, IdempotencyRecord inProgress, TimeSpan ttl, CancellationToken ct);

    /// <summary>Stores the completed response.</summary>
    Task CompleteAsync(string key, IdempotencyRecord completed, TimeSpan ttl, CancellationToken ct);

    /// <summary>Releases a reservation so the request can be retried (used after failures).</summary>
    Task ReleaseAsync(string key, CancellationToken ct);
}
