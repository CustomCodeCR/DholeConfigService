using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Dhole.Config.Api.Geography;
using Dhole.Config.Persistence.DbContexts;
using Dhole.Config.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class GeographicSyncTests
{
    [TestMethod]
    public async Task ScheduleAndFeedRecoveryUsePostgresWithoutStoppingHost()
    {
        var connection = Environment.GetEnvironmentVariable("DHOLE_GEOGRAPHY_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection))
            Assert.Inconclusive("DHOLE_GEOGRAPHY_TEST_POSTGRES must point to a disposable PostgreSQL 16 database.");

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var sql = new NpgsqlConnection(connection);
        await sql.OpenAsync(ct);
        await using var tx = await sql.BeginTransactionAsync(ct);
        await ExecuteAsync("CREATE SCHEMA config;");
        await ExecuteAsync(new AddGlobalLocations().UpOperations.OfType<SqlOperation>().Single().Sql);
        await ExecuteAsync("""
            INSERT INTO config.global_location_sync (feed, attempted_at, succeeded_at)
            SELECT feed, now() - interval '2 days', now() - interval '2 days'
            FROM unnest(ARRAY['US', 'XYZ', 'xx']) AS feed;
            INSERT INTO config.global_location_sync (feed, attempted_at, succeeded_at)
            SELECT feed, now(), now()
            FROM unnest(ARRAY['countries', 'unlocode', 'regions', 'cities500', 'CA']) AS feed;
            """);
        await tx.CommitAsync(ct);

        var options = new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(connection).Options;
        await using var db = new ServiceDbContext(options);
        await Assert.ThrowsExactlyAsync<FormatException>(() => db.Database.SqlQueryRaw<string>("""
            SELECT feed AS "Value" FROM config.global_location_sync
            WHERE feed ~ '^[A-Z]{2}$' AND succeeded_at < now() - interval '1 day'
            ORDER BY attempted_at LIMIT 5
            """).ToArrayAsync(ct));
        CollectionAssert.AreEqual(new[] { "US" }, await GeographicSync.DueCountriesAsync(db, ct));

        foreach (var alias in new[] { "Ho Chi Minh", "Ho Chi Minh City", "Hồ Chí Minh", "Saigon", "Sài Gòn" })
        {
            var ports = await GeographicCatalog.FindPortsByCityAsync(db, "VN", GeographicCatalog.Key(alias), ct);
            Assert.HasCount(1, ports);
            Assert.AreEqual("VNSGN", JsonSerializer.Deserialize<GeographicPlace>(ports[0].Data)?.Code);
            Assert.AreEqual("CY", JsonSerializer.Deserialize<GeographicPlace>(ports[0].Data)?.TerminalType);
        }
        Assert.HasCount(0, await GeographicCatalog.FindPortsByCityAsync(db, "VN", GeographicCatalog.Key("Ho Chi Mint"), ct));
        Assert.HasCount(0, await GeographicCatalog.FindPortsByCityAsync(db, "CR", GeographicCatalog.Key("Ho Chi Minh"), ct));

        var handler = new FeedHandler();
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddDbContext<ServiceDbContext>(o => o.UseNpgsql(connection));
        builder.Services.AddHttpClient(nameof(GeographicSync)).ConfigurePrimaryHttpMessageHandler(() => handler);
        builder.Services.AddSingleton<GeographicSync>();
        builder.Services.AddHostedService(services => services.GetRequiredService<GeographicSync>());
        using var host = builder.Build();
        await host.StartAsync(ct);
        var sync = host.Services.GetRequiredService<GeographicSync>();
        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();

        await handler.RequestedUs.Task.WaitAsync(ct);
        Assert.IsTrue(await sync.RefreshAsync("US", ct, background: true));
        Assert.AreEqual(3, handler.UsRequests);
        Assert.IsFalse(lifetime.ApplicationStopping.IsCancellationRequested);
        Assert.AreEqual("Healthy", JsonSerializer.SerializeToElement(sync.Status()).GetProperty("status").GetString());

        var first = await ReadIdsAsync();
        Assert.HasCount(4, first);
        await ExecuteAsync("""
            UPDATE config.global_location_sync
            SET attempted_at = now() - interval '2 days', succeeded_at = now() - interval '2 days' WHERE feed = 'US';
            """);
        Assert.IsTrue(await sync.RefreshAsync("US", ct, background: true));
        Assert.AreEqual(4, handler.UsRequests);
        CollectionAssert.AreEqual(first, await ReadIdsAsync());

        Assert.IsFalse(await sync.RefreshAsync("ZZ", ct, background: true));
        Assert.IsFalse(await sync.RefreshAsync("ZZ", ct, background: true));
        Assert.AreEqual(1, handler.InvalidRequests);
        Assert.IsFalse(lifetime.ApplicationStopping.IsCancellationRequested);
        var status = JsonSerializer.SerializeToElement(sync.Status());
        Assert.AreEqual("Degraded", status.GetProperty("status").GetString());
        Assert.AreEqual("feed:ZZ", status.GetProperty("failedOperations")[0].GetString());
        Assert.AreEqual(0, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM config.global_location_sync WHERE feed = 'ZZ' AND succeeded_at IS NOT NULL
            """).SingleAsync(ct));
        CollectionAssert.AreEqual(first, await ReadIdsAsync());

        var pending = sync.RefreshAsync("GB", ct, background: true);
        await handler.RequestedGb.Task.WaitAsync(ct);
        await host.StopAsync(ct);
        await Assert.ThrowsAsync<OperationCanceledException>(() => pending);
        Assert.IsTrue(handler.CancelledGb.Task.IsCompletedSuccessfully);

        async Task ExecuteAsync(string command)
        {
            await using var statement = new NpgsqlCommand(command, sql);
            await statement.ExecuteNonQueryAsync(ct);
        }
        Task<Guid[]> ReadIdsAsync() => db.Database.SqlQueryRaw<Guid>("""
            SELECT id AS "Value" FROM config.global_locations ORDER BY id
            """).ToArrayAsync(ct);
    }

    private sealed class FeedHandler : HttpMessageHandler
    {
        internal readonly TaskCompletionSource RequestedUs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource RequestedGb = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource CancelledGb = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int UsRequests;
        internal int InvalidRequests;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            switch (request.RequestUri!.Segments[^1])
            {
                case "US.zip":
                    RequestedUs.TrySetResult();
                    if (Interlocked.Increment(ref UsRequests) < 3)
                        return new(HttpStatusCode.ServiceUnavailable);
                    return new(HttpStatusCode.OK) { Content = new ByteArrayContent(CityArchive()) };
                case "ZZ.zip":
                    Interlocked.Increment(ref InvalidRequests);
                    throw new InvalidOperationException("Simulated permanent program error");
                case "GB.zip":
                    RequestedGb.TrySetResult();
                    try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
                    finally { CancelledGb.TrySetResult(); }
                    throw new InvalidOperationException("The request should have been cancelled.");
                default:
                    throw new InvalidOperationException("Unexpected fixture feed");
            }
        }

        private static byte[] CityArchive()
        {
            using var buffer = new MemoryStream();
            using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            using (var writer = new StreamWriter(archive.CreateEntry("US.txt").Open()))
            {
                const string row = "4164138\tMiami\tMiami\t\t25.77\t-80.19\tP\tPPL\tUS\t\tFL\t\t\t\t0\t\t0\tAmerica/New_York\t2026-01-01";
                writer.WriteLine(row);
                writer.WriteLine(row);
            }
            return buffer.ToArray();
        }
    }
}
