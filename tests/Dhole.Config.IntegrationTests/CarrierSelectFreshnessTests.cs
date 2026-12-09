using System.Reflection;
using Dhole.Config.Application.Abstractions.Cache;
using Dhole.Config.Application.Abstractions.Repositories;
using Dhole.Config.Application.CatalogItems.GetCatalogItemsForSelect;
using Dhole.Config.Contracts.Catalogs;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class CarrierSelectFreshnessTests
{
    public class StubProxy : DispatchProxy
    {
        public Func<MethodInfo, object?> Handle { get; set; } = _ => throw new InvalidOperationException();
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handle(targetMethod!);
    }

    [TestMethod]
    public async Task CarrierSelectUsesCurrentRowsInsteadOfStaleRedisSnapshot()
    {
        var id = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        IReadOnlyCollection<CatalogItemSelectDto> rows = [];
        IReadOnlyCollection<CatalogItemDto> canonical = [];
        var repository = DispatchProxy.Create<ICatalogItemRepository, StubProxy>();
        ((StubProxy)(object)repository).Handle = method => method.Name switch
        {
            nameof(ICatalogItemRepository.GetForSelectAsync) => Task.FromResult(rows),
            nameof(ICatalogItemRepository.GetActiveByGroupSlugAsync) => Task.FromResult(canonical),
            _ => throw new InvalidOperationException(method.Name)
        };
        var cache = DispatchProxy.Create<IConfigCacheService, StubProxy>();
        ((StubProxy)(object)cache).Handle = method => throw new InvalidOperationException("Carrier select must not use Redis: " + method.Name);
        var handler = new GetCatalogItemsForSelectQueryHandler(repository, cache);
        var query = new GetCatalogItemsForSelectQuery(null, "carriers", null);
        Assert.AreEqual(0, (await handler.HandleAsync(query)).Count);

        rows = [new("seaboard", "SEABOARD", id, "NAV-2026-012", "seaboard", null, true)];
        canonical = [new(id, groupId, "CAT-2026-0006", "carriers", "NAV-2026-012", "seaboard", "SEABOARD", null, "SEABOARD", null, 12, false, true, DateTime.UtcNow, null)];
        var selected = (await handler.HandleAsync(query)).Single();
        Assert.AreEqual(id, selected.Id);
        Assert.AreEqual("SEABOARD", selected.Value);

        rows = [];
        canonical = [];
        Assert.AreEqual(0, (await handler.HandleAsync(query)).Count);
    }
}
