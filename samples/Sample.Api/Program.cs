using AspNetCore.Idempotency;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddIdempotency(o => o.Expiration = TimeSpan.FromHours(24));

var app = builder.Build();

app.UseIdempotency();

var orders = new List<Order>();

// Retrying this request with the same Idempotency-Key creates the order only once.
app.MapPost("/orders", (CreateOrder request) =>
    {
        var order = new Order(Guid.NewGuid(), request.Product, request.Quantity, DateTimeOffset.UtcNow);
        orders.Add(order);
        return Results.Created($"/orders/{order.Id}", order);
    })
    .WithIdempotency(requireKey: true);

app.MapGet("/orders", () => orders);

app.Run();

record CreateOrder(string Product, int Quantity);
record Order(Guid Id, string Product, int Quantity, DateTimeOffset CreatedAt);
