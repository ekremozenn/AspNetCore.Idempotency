namespace AspNetCore.Idempotency;

/// <summary>
/// Marks an endpoint (controller action or minimal API) as idempotent.
/// Requests carrying an idempotency key are executed at most once; retries get the stored response.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class IdempotentAttribute : Attribute
{
    /// <summary>When <c>true</c>, requests without an idempotency key are rejected with 400.</summary>
    public bool RequireKey { get; set; }
}
