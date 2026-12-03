using Microsoft.AspNetCore.Http;

namespace AspNetCore.Idempotency;

/// <summary>Options for the idempotency middleware.</summary>
public sealed class IdempotencyOptions
{
    /// <summary>Request header that carries the idempotency key. Default: <c>Idempotency-Key</c>.</summary>
    public string HeaderName { get; set; } = "Idempotency-Key";

    /// <summary>Header added to replayed responses. Default: <c>Idempotent-Replayed</c>.</summary>
    public string ReplayedHeaderName { get; set; } = "Idempotent-Replayed";

    /// <summary>How long a completed response is kept and replayed. Default: 24 hours.</summary>
    public TimeSpan Expiration { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// How long a request may stay "in progress" before the key can be used again
    /// (protects against a crashed instance locking a key forever). Default: 2 minutes.
    /// </summary>
    public TimeSpan InProgressTimeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Maximum key length. Default: 255.</summary>
    public int MaxKeyLength { get; set; } = 255;

    /// <summary>Responses larger than this are not cached. Default: 1 MB.</summary>
    public int MaxResponseBodyBytes { get; set; } = 1024 * 1024;

    /// <summary>
    /// Partitions keys so two clients cannot read each other's responses with the same key.
    /// Default: the authenticated user name, or "anonymous".
    /// </summary>
    public Func<HttpContext, string> ScopeSelector { get; set; } =
        ctx => ctx.User.Identity is { IsAuthenticated: true, Name: { } name } ? name : "anonymous";
}
