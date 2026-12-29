using CustomCodeFramework.Api.DependencyInjection;
using CustomCodeFramework.Api.Swagger;
using CustomCodeFramework.Core.Abstractions;
using Dhole.Config.Api.Endpoints;
using Dhole.Config.Api.Grpc;
using Dhole.Config.Api.Geography;
using Dhole.Config.Api.Middleware;
using Dhole.Config.Application.Abstractions.Cache;
using Dhole.Config.Application.DependencyInjection;
using Dhole.Config.Infrastructure.DependencyInjection;
using Dhole.Config.Infrastructure.Time;
using Dhole.Config.Persistence.DbContexts;
using Dhole.Config.Persistence.DependencyInjection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
// Match the finite ecosystem header budget for granular JWT claims.
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestHeadersTotalSize = 128 * 1024;
    options.Limits.Http2.MaxRequestHeaderFieldSize = 128 * 1024;
});

const string CorsPolicyName = "DholeWebCors";

builder.Services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();

builder.Services.AddCustomCodeApiWithSwagger(title: "Dhole Config Service", version: "v1");

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        CorsPolicyName,
        policy =>
        {
            policy
                .WithOrigins(
                    "https://dhole.customcodecr.com",
                    "https://sistema.logisticacastrofallas.com",
                    "https://logisticacastrofallas.com",
                    "https://www.logisticacastrofallas.com",
                    "http://localhost:5173",
                    "http://127.0.0.1:5173",
                    "http://192.168.1.193:5173",
                    "http://192.168.1.12:5173"
                )
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    );
});

builder.Services.AddGrpc();
builder.Services.AddHttpClient();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient(nameof(GeographicSync), client =>
{
    client.Timeout = TimeSpan.FromSeconds(45);
    client.MaxResponseContentBufferSize = 96 * 1024 * 1024;
});
builder.Services.AddSingleton<GeographicSync>();
builder.Services.AddHostedService<GeographicSync>(services => services.GetRequiredService<GeographicSync>());
builder.Services.AddScoped<GeographicCatalog>();
builder.Services.AddScoped<RouteLocationResolver>();

builder.Services.AddApplication();
builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseCustomCodeApi();

app.UseCors(CorsPolicyName);

if (app.Environment.IsDevelopment())
{
    app.UseCustomCodeSwagger();
}

app.MapGet(
        "/health",
        (GeographicSync geographicSync) =>
        {
            return Results.Ok(
                new
                {
                    service = "DholeConfigService",
                    status = "Healthy",
                    geographicSync = geographicSync.Status(),
                    timestamp = DateTimeOffset.UtcNow,
                }
            );
        }
    )
    .AllowAnonymous();

app.UseAuthentication();
app.UseMiddleware<AuditExecutionContextMiddleware>();
app.UseAuthorization();
app.UseMiddleware<AuditEndpointMiddleware>();

app.MapGrpcService<ConfigCatalogGrpcService>();

app.MapCatalogGroupEndpoints();
app.MapCatalogItemEndpoints();
app.MapOperationsTransitionRuleEndpoints();
app.MapOperationsRouteLocationEndpoints();
app.MapOperationsDestinationProfileEndpoints();
app.MapSrmCatalogEndpoints();
app.MapPublicPricingWarehouseEndpoints();
app.MapPublicPricingWarehouseLookupEndpoints();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ServiceDbContext>();
    await dbContext.Database.MigrateAsync();

    // Some catalog migrations seed reference data directly in PostgreSQL. Clear the
    // Redis-backed catalog caches after migrations so newly seeded items and current
    // business/display Values are visible instead of serving stale select snapshots.
    var cache = scope.ServiceProvider.GetRequiredService<IConfigCacheService>();
    foreach (var slug in new[]
             {
                 "internal-directory",
                 "employee-directory",
                 "pricing-warehouses",
                 "pricing-clients",
                 "pricing-sales-executives",
                 "country-vat-rates",
                 "agents",
                 "currencies",
                 "pol",
                 "poe",
                 "pod",
                 "land-equipment-types",
                 "land-equipment-sizes",
                 "land-equipment-kinds",
             })
    {
        await cache.RemoveCatalogGroupCacheAsync(slug);
    }
}

// Dhole API Manager: authenticated runtime inventory, not a public proxy.
app.MapGet("/api/internal/third-party-route-catalog", (HttpContext http) =>
{
    if (!Dhole.Config.Api.Authorization.RouteCatalogAuthorization.Allows(http)) return (IResult)Results.StatusCode(StatusCodes.Status403Forbidden);
    var routes = new List<object>();
    foreach (var source in ((Microsoft.AspNetCore.Routing.IEndpointRouteBuilder)app).DataSources)
        foreach (var endpoint in source.Endpoints.OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>())
        {
            var methods = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods;
            if (methods is null || endpoint.RoutePattern.RawText is not { } path) continue;
            foreach (var method in methods)
                if (method is "GET" or "POST" or "PUT" or "PATCH" or "DELETE")
                    routes.Add(new { method, path = "/" + path.TrimStart('/') });
        }
    return (IResult)Results.Ok(routes);
}).RequireAuthorization().ExcludeFromDescription();




app.Run();