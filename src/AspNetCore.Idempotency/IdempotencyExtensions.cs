using AspNetCore.Idempotency;
using Microsoft.Extensions.DependencyInjection.Extensions;

// Extensions live in the framework namespaces so they show up without extra usings.
namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>Service registration for idempotency.</summary>
    public static class IdempotencyServiceCollectionExtensions
    {
        /// <summary>
        /// Registers the idempotency services. Uses <c>IDistributedCache</c>; an in-memory cache is
        /// registered if none exists. Replace <see cref="IIdempotencyStore"/> for custom storage.
        /// </summary>
        public static IServiceCollection AddIdempotency(this IServiceCollection services, Action<IdempotencyOptions>? configure = null)
        {
            services.AddOptions<IdempotencyOptions>();
            if (configure is not null)
                services.Configure(configure);

            services.AddDistributedMemoryCache();
            services.TryAddSingleton<IIdempotencyStore, DistributedCacheIdempotencyStore>();
            return services;
        }
    }
}

namespace Microsoft.AspNetCore.Builder
{
    /// <summary>Pipeline and endpoint extensions for idempotency.</summary>
    public static class IdempotencyApplicationBuilderExtensions
    {
        /// <summary>
        /// Adds the idempotency middleware. Call it after <c>UseRouting</c>, authentication and authorization
        /// (with minimal hosting, routing runs first automatically).
        /// </summary>
        public static IApplicationBuilder UseIdempotency(this IApplicationBuilder app)
            => app.UseMiddleware<IdempotencyMiddleware>();

        /// <summary>Marks a minimal API endpoint as idempotent.</summary>
        public static TBuilder WithIdempotency<TBuilder>(this TBuilder builder, bool requireKey = false)
            where TBuilder : IEndpointConventionBuilder
            => builder.WithMetadata(new IdempotentAttribute { RequireKey = requireKey });
    }
}
