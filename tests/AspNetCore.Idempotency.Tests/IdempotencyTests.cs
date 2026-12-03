using System.Net;
using System.Net.Http.Json;
using AspNetCore.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCore.Idempotency.Tests;

public sealed class IdempotencyTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private int _executions;
    private TaskCompletionSource _slowGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _fail = true;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddIdempotency();

        _app = builder.Build();
        _app.UseIdempotency();

        _app.MapPost("/orders", (OrderRequest request) =>
        {
            var id = Interlocked.Increment(ref _executions);
            return Results.Created($"/orders/{id}", new { id, request.Product });
        }).WithIdempotency();

        _app.MapPost("/required", () => Results.Ok()).WithIdempotency(requireKey: true);

        _app.MapPost("/slow", async () =>
        {
            Interlocked.Increment(ref _executions);
            await _slowGate.Task;
            return Results.Ok();
        }).WithIdempotency();

        _app.MapPost("/flaky", () =>
        {
            Interlocked.Increment(ref _executions);
            return _fail ? Results.StatusCode(503) : Results.Ok("done");
        }).WithIdempotency();

        _app.MapPost("/plain", () => Interlocked.Increment(ref _executions));

        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private Task<HttpResponseMessage> Post(string url, string? key, object? body = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body ?? new OrderRequest("Keyboard")),
        };
        if (key is not null)
            request.Headers.Add("Idempotency-Key", key);
        return _client.SendAsync(request);
    }

    [Fact]
    public async Task Retry_with_same_key_replays_the_first_response()
    {
        var first = await Post("/orders", "key-1");
        var second = await Post("/orders", "key-1");

        Assert.Equal(1, _executions);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(first.Headers.Location, second.Headers.Location);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.Equal("application/json; charset=utf-8", second.Content.Headers.ContentType?.ToString());
        Assert.False(first.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal("true", second.Headers.GetValues("Idempotent-Replayed").Single());
    }

    [Fact]
    public async Task Different_keys_execute_separately()
    {
        await Post("/orders", "key-a");
        await Post("/orders", "key-b");
        Assert.Equal(2, _executions);
    }

    [Fact]
    public async Task Requests_without_key_are_not_deduplicated()
    {
        await Post("/orders", null);
        await Post("/orders", null);
        Assert.Equal(2, _executions);
    }

    [Fact]
    public async Task Same_key_with_different_body_returns_422()
    {
        await Post("/orders", "key-2", new OrderRequest("Keyboard"));
        var response = await Post("/orders", "key-2", new OrderRequest("Mouse"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(1, _executions);
    }

    [Fact]
    public async Task Concurrent_request_with_same_key_returns_409()
    {
        var first = Post("/slow", "key-3");
        while (Volatile.Read(ref _executions) == 0)
            await Task.Delay(10);

        var second = await Post("/slow", "key-3");
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        _slowGate.SetResult();
        Assert.Equal(HttpStatusCode.OK, (await first).StatusCode);
        Assert.Equal(1, _executions);
    }

    [Fact]
    public async Task Server_errors_are_not_cached_so_the_client_can_retry()
    {
        var failed = await Post("/flaky", "key-4");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);

        _fail = false;
        var retried = await Post("/flaky", "key-4");

        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        Assert.Equal(2, _executions);
    }

    [Fact]
    public async Task Missing_key_on_required_endpoint_returns_400()
    {
        var response = await Post("/required", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Too_long_key_returns_400()
    {
        var response = await Post("/orders", new string('k', 256));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _executions);
    }

    [Fact]
    public async Task Endpoints_without_metadata_are_untouched()
    {
        await Post("/plain", "key-5");
        await Post("/plain", "key-5");
        Assert.Equal(2, _executions);
    }

    public sealed record OrderRequest(string Product);
}
