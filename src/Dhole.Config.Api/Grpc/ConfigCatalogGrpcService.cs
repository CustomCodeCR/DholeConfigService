using Dhole.Config.Api.Geography;
using Dhole.Config.Application.Abstractions.Repositories;
using Dhole.Config.Contracts.Catalogs;
using Dhole.Config.Contracts.Grpc;
using Grpc.Core;

namespace Dhole.Config.Api.Grpc;

public sealed class ConfigCatalogGrpcService(ICatalogItemRepository catalogItemRepository)
    : ConfigCatalogGrpc.ConfigCatalogGrpcBase
{
    public override async Task<ResolveRouteLocationResponse> ResolveRouteLocation(
        ResolveRouteLocationRequest request, ServerCallContext context)
    {
        var resolver = context.GetHttpContext().RequestServices.GetRequiredService<RouteLocationResolver>();
        static string? Optional(string value) => value.Length == 0 ? null : value;
        var result = await resolver.ResolveAsync(Guid.TryParse(request.Id, out var id) ? id : Guid.Empty,
            Optional(request.Role), Optional(request.Label), Optional(request.Country), Optional(request.Code),
            Optional(request.TerminalType), context.CancellationToken);
        return result.Location is { } location
            ? new() { CanonicalId = (location.CanonicalId ?? location.Id).ToString("D"), Label = location.Label,
                Country = location.CountryCode, TerminalType = location.TerminalType }
            : new() { Reason = result.Reason ?? "LOCATION_REFERENCE_INVALID" };
    }

    public override async Task<CatalogItemGrpcResponse> GetCatalogItemById(
        GetCatalogItemByIdGrpcRequest request,
        ServerCallContext context
    )
    {
        if (!Guid.TryParse(request.CatalogItemId, out var catalogItemId))
        {
            return new CatalogItemGrpcResponse { Found = false };
        }

        var item = await catalogItemRepository.GetLookupByIdAsync(
            catalogItemId,
            context.CancellationToken
        );

        return ToResponse(item);
    }

    public override async Task<CatalogItemGrpcResponse> GetCatalogItemBySlug(
        GetCatalogItemBySlugGrpcRequest request,
        ServerCallContext context
    )
    {
        var item = await catalogItemRepository.GetLookupAsync(
            request.CatalogGroupSlug,
            request.CatalogItemSlug,
            context.CancellationToken
        );

        return ToResponse(item);
    }

    public override async Task<CatalogItemGrpcResponse> GetCatalogItemByCode(
        GetCatalogItemByCodeGrpcRequest request,
        ServerCallContext context
    )
    {
        var item = await catalogItemRepository.GetLookupByCodeAsync(
            request.CatalogGroupSlug,
            request.CatalogItemCode,
            context.CancellationToken
        );

        return ToResponse(item);
    }

    public override async Task<CatalogItemGrpcResponse> ResolveCatalogItem(
        ResolveCatalogItemGrpcRequest request,
        ServerCallContext context
    )
    {
        var item = await catalogItemRepository.ResolveLookupAsync(
            request.CatalogGroupSlug,
            request.Value,
            context.CancellationToken
        );

        return ToResponse(item);
    }

    public override async Task<ValidateCatalogItemGrpcResponse> ValidateCatalogItem(
        ValidateCatalogItemGrpcRequest request,
        ServerCallContext context
    )
    {
        var item = await catalogItemRepository.GetLookupAsync(
            request.CatalogGroupSlug,
            request.CatalogItemSlug,
            context.CancellationToken
        );

        return new ValidateCatalogItemGrpcResponse
        {
            IsValid = item?.IsActive == true,
            CatalogGroupSlug = request.CatalogGroupSlug,
            CatalogItemSlug = request.CatalogItemSlug,
            Item = item is null ? null : ToModel(item)
        };
    }

    public override async Task<CatalogItemListGrpcResponse> GetActiveCatalogItemsByGroup(
        GetActiveCatalogItemsByGroupGrpcRequest request,
        ServerCallContext context
    )
    {
        var items = await catalogItemRepository.GetActiveLookupsByGroupSlugAsync(
            request.CatalogGroupSlug,
            context.CancellationToken
        );

        var response = new CatalogItemListGrpcResponse();
        response.Items.AddRange(items.Select(ToModel));

        return response;
    }

    private static CatalogItemGrpcResponse ToResponse(CatalogItemLookupDto? item)
    {
        if (item is null)
        {
            return new CatalogItemGrpcResponse { Found = false };
        }

        return new CatalogItemGrpcResponse
        {
            Found = true,
            Item = ToModel(item)
        };
    }

    private static CatalogItemGrpcModel ToModel(CatalogItemLookupDto item)
    {
        return new CatalogItemGrpcModel
        {
            Id = item.Id.ToString(),
            CatalogGroupId = item.CatalogGroupId.ToString(),
            CatalogGroupCode = item.CatalogGroupCode,
            CatalogGroupSlug = item.CatalogGroupSlug,
            Code = item.Code,
            Slug = item.Slug,
            Name = item.Name,
            Value = item.Value ?? string.Empty,
            MetadataJson = item.MetadataJson ?? string.Empty,
            IsActive = item.IsActive
        };
    }
}
