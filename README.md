# AspNetCore.Idempotency

[![CI](https://github.com/ekremozenn/AspNetCore.Idempotency/actions/workflows/ci.yml/badge.svg)](https://github.com/ekremozenn/AspNetCore.Idempotency/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-8%20%7C%2010-512BD4?logo=dotnet)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

**Idempotency-Key** middleware for ASP.NET Core. Clients can safely retry `POST` / `PATCH` requests — after a timeout, a dropped connection or a double click — and the operation still runs **only once**.

The same pattern payment APIs use: send a unique key with the request; the first request executes, retries with the same key get the stored response back.

## Quick start

```csharp
builder.Services.AddIdempotency();

var app = builder.Build();
app.UseIdempotency();

app.MapPost("/orders", (CreateOrder request) => { /* create order */ })
   .WithIdempotency(requireKey: true);
```

Controllers:

```csharp
[HttpPost, Idempotent(RequireKey = true)]
public IActionResult CreatePayment(PaymentRequest request) { ... }
```

```http
POST /orders
Idempotency-Key: 3f1c2a7e-order-001
Content-Type: application/json

{ "product": "Keyboard", "quantity": 1 }
```

## Behaviour

| Situation | Response |
| --- | --- |
| First request with a key | Executed normally, response stored |
| Retry with the same key and same request | Stored response replayed (status, body, `Content-Type`, `Location`) with `Idempotent-Replayed: true` |
| Same key, different request body/path | `422 Unprocessable Entity` |
| Same key while the first request is still running | `409 Conflict` |
| Handler returns `5xx` or throws | Nothing stored — the client may retry with the same key |
| No key, `RequireKey = false` | Executed normally, no deduplication |
| No key, `RequireKey = true` | `400 Bad Request` |

Errors are returned as RFC 7807 `application/problem+json`. Keys are scoped per authenticated user, so two clients cannot read each other's responses with the same key.

## Options

```csharp
builder.Services.AddIdempotency(o =>
{
    o.HeaderName = "Idempotency-Key";
    o.Expiration = TimeSpan.FromHours(24);           // how long responses are replayed
    o.InProgressTimeout = TimeSpan.FromMinutes(2);   // frees keys locked by a crashed request
    o.MaxResponseBodyBytes = 1024 * 1024;            // larger responses are not stored
    o.ScopeSelector = ctx => ctx.User.FindFirst("tenant_id")?.Value ?? "anonymous";
});
```

## Storage

By default records are kept in `IDistributedCache` (in-memory unless you register Redis, SQL Server, etc.). Reservations are atomic within a process. For several instances behind a load balancer, implement `IIdempotencyStore` on a store with an atomic *set-if-not-exists* (e.g. Redis `SET NX`):

```csharp
builder.Services.AddSingleton<IIdempotencyStore, RedisIdempotencyStore>();
builder.Services.AddIdempotency();
```

## Sample & tests

- `samples/Sample.Api` — minimal API with an idempotent `POST /orders` and a `requests.http` file
- `tests` — integration tests on `TestServer` covering replay, conflicts, key reuse and retries after errors

```bash
dotnet test
```

## License

[MIT](LICENSE)
