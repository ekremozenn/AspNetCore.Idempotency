using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace AspNetCore.Idempotency;

/// <summary>
/// Executes requests to <see cref="IdempotentAttribute"/> endpoints at most once per idempotency key
/// and replays the stored response for retries.
/// </summary>
public sealed class IdempotencyMiddleware(RequestDelegate next, IIdempotencyStore store, IOptions<IdempotencyOptions> options)
{
    private readonly IdempotencyOptions _options = options.Value;

    /// <summary>Processes a request.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var metadata = context.GetEndpoint()?.Metadata.GetMetadata<IdempotentAttribute>();
        if (metadata is null || HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)
            || HttpMethods.IsOptions(context.Request.Method))
        {
            await next(context);
            return;
        }

        string? key = context.Request.Headers[_options.HeaderName];
        if (string.IsNullOrWhiteSpace(key))
        {
            if (metadata.RequireKey)
            {
                await Problem(context, StatusCodes.Status400BadRequest, "Missing idempotency key",
                    $"This endpoint requires the '{_options.HeaderName}' header.");
                return;
            }

            await next(context);
            return;
        }

        if (key.Length > _options.MaxKeyLength)
        {
            await Problem(context, StatusCodes.Status400BadRequest, "Invalid idempotency key",
                $"The '{_options.HeaderName}' header must be at most {_options.MaxKeyLength} characters.");
            return;
        }

        var storeKey = $"idempotency:{_options.ScopeSelector(context)}:{key}";
        var fingerprint = await FingerprintAsync(context.Request);
        var ct = context.RequestAborted;

        var existing = await store.TryReserveAsync(
            storeKey, new IdempotencyRecord { InProgress = true, Fingerprint = fingerprint }, _options.InProgressTimeout, ct);

        if (existing is not null)
        {
            if (existing.Fingerprint != fingerprint)
            {
                await Problem(context, StatusCodes.Status422UnprocessableEntity, "Idempotency key reused",
                    "This idempotency key was already used with a different request.");
            }
            else if (existing.InProgress)
            {
                await Problem(context, StatusCodes.Status409Conflict, "Request in progress",
                    "A request with this idempotency key is still being processed. Retry later.");
            }
            else
            {
                await ReplayAsync(context, existing);
            }
            return;
        }

        await ExecuteAndStoreAsync(context, storeKey, fingerprint);
    }

    private async Task ExecuteAndStoreAsync(HttpContext context, string storeKey, string fingerprint)
    {
        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await next(context);
        }
        catch
        {
            context.Response.Body = originalBody;
            await store.ReleaseAsync(storeKey, CancellationToken.None);
            throw;
        }

        context.Response.Body = originalBody;
        buffer.Position = 0;
        await buffer.CopyToAsync(originalBody, context.RequestAborted);

        var status = context.Response.StatusCode;
        if (status >= 500 || buffer.Length > _options.MaxResponseBodyBytes)
        {
            // Server errors are not final: let the client retry with the same key.
            await store.ReleaseAsync(storeKey, CancellationToken.None);
            return;
        }

        await store.CompleteAsync(storeKey, new IdempotencyRecord
        {
            Fingerprint = fingerprint,
            StatusCode = status,
            ContentType = context.Response.ContentType,
            Location = context.Response.Headers.Location,
            Body = buffer.ToArray(),
        }, _options.Expiration, CancellationToken.None);
    }

    private async Task ReplayAsync(HttpContext context, IdempotencyRecord record)
    {
        context.Response.StatusCode = record.StatusCode;
        if (record.ContentType is not null)
            context.Response.ContentType = record.ContentType;
        if (record.Location is not null)
            context.Response.Headers.Location = record.Location;
        context.Response.Headers[_options.ReplayedHeaderName] = "true";
        await context.Response.Body.WriteAsync(record.Body, context.RequestAborted);
    }

    private static async Task<string> FingerprintAsync(HttpRequest request)
    {
        request.EnableBuffering();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes($"{request.Method} {request.Path}{request.QueryString}\n"));

        var chunk = new byte[8192];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, request.HttpContext.RequestAborted)) > 0)
            hash.AppendData(chunk, 0, read);

        request.Body.Position = 0;
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static Task Problem(HttpContext context, int status, string title, string detail)
    {
        context.Response.StatusCode = status;
        return Results.Problem(detail: detail, statusCode: status, title: title).ExecuteAsync(context);
    }
}
