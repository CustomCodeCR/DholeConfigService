using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CustomCodeFramework.Api.Responses;
using CustomCodeFramework.Cqrs.Dispatching;
using CustomCodeFramework.Messaging.Outbox;
using Dhole.Config.Api.Authorization;
using Dhole.Config.Api.Extensions;
using Dhole.Config.Application.Abstractions.Repositories;
using Dhole.Config.Application.CatalogGroups.CreateCatalogGroup;
using Dhole.Config.Application.CatalogItems.CreateCatalogItem;
using Dhole.Config.Application.CatalogItems.DeleteCatalogItem;
using Dhole.Config.Application.CatalogItems.GetCatalogItemsByGroupSlug;
using Dhole.Config.Application.CatalogItems.UpdateCatalogItem;
using Dhole.Config.Contracts.Catalogs;
using Dhole.Config.Persistence.DbContexts;
using Dhole.Config.Persistence.Messaging;

namespace Dhole.Config.Api.Endpoints;

/// <summary>
/// Dedicated SRM façade backed by the SAME Config catalog tables.
/// No generic Config permissions are exposed through these fixed-scope routes.
/// </summary>
public static class SrmCatalogEndpoints
{
    private const string Suppliers = "srm-suppliers";
    private const string Evaluations = "srm-evaluations";
    private const string Contracts = "srm-contracts";

    public static IEndpointRouteBuilder MapSrmCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var route = app.MapGroup("/api/config/srm")
            .WithTags("SRM")
            .RequireAuthorization();

        route.MapGet("/suppliers", (IQueryDispatcher queries, CancellationToken ct) =>
            ReadAsync(Suppliers, queries, ct))
            .RequireScope(GranularSrmScopeNames.SuppliersView);
        route.MapGet("/supplier-types", (IQueryDispatcher queries, CancellationToken ct) =>
            ReadAsync("srm-supplier-types", queries, ct))
            .RequireScope(GranularSrmScopeNames.SupplierTypesView);
        // Cost editors receive only minimal supplier identities, not contacts or fiscal data.
        route.MapGet("/pricing-suppliers", PricingSupplierOptionsAsync)
            .RequireScope(GranularSrmScopeNames.PricingSuppliersView);
        // Read-only discovery of legacy Pricing carrier/agent directories.
        route.MapGet("/legacy-partners", LegacyPartnersAsync)
            .RequireScope(GranularSrmScopeNames.LegacyPartnersView);
        // Non-destructive import with stable origin key; Pricing keeps its old code
        // until a separate contract migration and reconciliation are completed.
        route.MapPost("/legacy-partners/{source}/{legacyId:guid}/import", ImportLegacyAsync)
            .RequireScope(GranularSrmScopeNames.LegacyPartnersImport);
        route.MapGet("/evaluations", (IQueryDispatcher queries, CancellationToken ct) =>
            ReadAsync(Evaluations, queries, ct))
            .RequireScope(GranularSrmScopeNames.EvaluationsView);
        route.MapGet("/contracts", (IQueryDispatcher queries, CancellationToken ct) =>
            ReadAsync(Contracts, queries, ct))
            .RequireScope(GranularSrmScopeNames.ContractsView);

        route.MapPost("/suppliers", (
                SrmRecordRequest input, IQueryDispatcher queries, ICommandDispatcher commands,
                ICatalogGroupRepository groups, ICatalogItemRepository items, HttpContext context,
                CancellationToken ct) =>
            CreateAsync(Suppliers, "Proveedores SRM", input, commands, groups, items, context, ct))
            .RequireScope(GranularSrmScopeNames.SuppliersCreate);

        route.MapPost("/evaluations", (
                SrmRecordRequest input, ICommandDispatcher commands,
                ICatalogGroupRepository groups, ICatalogItemRepository items, HttpContext context,
                CancellationToken ct) =>
            CreateAsync(Evaluations, "Evaluaciones SRM", input, commands, groups, items, context, ct))
            .RequireScope(GranularSrmScopeNames.EvaluationsCreate);

        route.MapPost("/contracts", (
                SrmRecordRequest input, ICommandDispatcher commands,
                ICatalogGroupRepository groups, ICatalogItemRepository items, HttpContext context,
                CancellationToken ct) =>
            CreateAsync(Contracts, "Contratos SRM", input, commands, groups, items, context, ct))
            .RequireScope(GranularSrmScopeNames.ContractsCreate);

        route.MapPut("/suppliers/{supplierId:guid}", (
                Guid supplierId, SrmRecordRequest input, ICommandDispatcher commands,
                ICatalogGroupRepository groups, ICatalogItemRepository items, HttpContext context,
                CancellationToken ct) =>
            UpdateSupplierAsync(supplierId, input, commands, groups, items, context, ct))
            .RequireScope(GranularSrmScopeNames.SuppliersEdit);

        route.MapDelete("/suppliers/{supplierId:guid}", (
                Guid supplierId, IQueryDispatcher queries, ICommandDispatcher commands,
                ICatalogGroupRepository groups, ICatalogItemRepository items,
                ServiceDbContext db, IConfiguration configuration, HttpContext context,
                CancellationToken ct) =>
            DeleteSupplierAsync(supplierId, queries, commands, groups, items, db, configuration, context, ct))
            .RequireScope(GranularSrmScopeNames.SuppliersArchive);

        route.MapSrmSupplierBankEndpoints();
        route.MapSrmSupplierFollowupEndpoints();
        route.MapSrmSupplierRouteEndpoints();
        route.MapSrmHaciendaEndpoints();

        return app;
    }

    private sealed record LegacyPartnerDto(
        string SourceGroup, Guid Id, string Code, string Name, bool Imported);

    private static Guid? LegacyLink(CatalogItemDto row)
    {
        if (string.IsNullOrWhiteSpace(row.MetadataJson)) return null;
        try
        {
            using var document = JsonDocument.Parse(row.MetadataJson);
            if (document.RootElement.TryGetProperty("legacyConfigId", out var node) &&
                node.ValueKind == JsonValueKind.String &&
                Guid.TryParse(node.GetString(), out var id)) return id;
        }
        catch (JsonException) { /* Legacy SRM records may not have structured metadata. */ }
        return null;
    }

    private static async Task<IResult> PricingSupplierOptionsAsync(
        IQueryDispatcher queries, CancellationToken ct)
    {
        var rows = await queries.DispatchAsync(new GetCatalogItemsByGroupSlugQuery(Suppliers), ct);
        var options = rows.Where(x => x.IsActive).Select(x =>
        {
            var supplierType = "other";
            var modes = new List<string>();
            try
            {
                using var doc = JsonDocument.Parse(x.MetadataJson ?? "{}");
                if (doc.RootElement.TryGetProperty("supplierType", out var type) &&
                    type.ValueKind == JsonValueKind.String)
                    supplierType = type.GetString() ?? "other";
                if (doc.RootElement.TryGetProperty("shipmentModes", out var shipments) &&
                    shipments.ValueKind == JsonValueKind.Array)
                    modes = shipments.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.String)
                        .Select(m => m.GetString()!).ToList();
            }
            catch (JsonException) { /* Legacy supplier metadata may be malformed. */ }
            return new { x.Id, x.Name, x.Code, x.IsActive, SupplierType = supplierType,
                ShipmentModes = modes.ToArray() };
        }).ToArray();
        return Results.Ok(options);
    }

    private static async Task<IResult> LegacyPartnersAsync(
        IQueryDispatcher queries, CancellationToken ct)
    {
        var srms = await queries.DispatchAsync(new GetCatalogItemsByGroupSlugQuery(Suppliers), ct);
        var imported = srms.Select(LegacyLink).Where(x => x.HasValue)
            .Select(x => x!.Value).ToHashSet();

        var result = new List<LegacyPartnerDto>();
        foreach (var source in new[] { "carriers", "agents" })
        {
            var entries = await queries.DispatchAsync(
                new GetCatalogItemsByGroupSlugQuery(source), ct);
            result.AddRange(entries.Select(x => new LegacyPartnerDto(
                source, x.Id, x.Code, x.Name, imported.Contains(x.Id))));
        }
        return Results.Ok(result.OrderBy(x => x.SourceGroup)
            .ThenBy(x => x.Name).ToArray());
    }

    private static async Task<IResult> ImportLegacyAsync(
        string source, Guid legacyId, IQueryDispatcher queries,
        ICommandDispatcher commands, ICatalogGroupRepository groups,
        ICatalogItemRepository items, HttpContext context, CancellationToken ct)
    {
        if (source is not ("carriers" or "agents") || legacyId == Guid.Empty)
            return Results.BadRequest(new { code = "srm_invalid_legacy_source" });
        var originGroup = await groups.GetBySlugAsync(source, ct);
        var origin = await items.GetByIdAsync(legacyId, ct);
        if (originGroup is null || origin is null || origin.IsDeleted ||
            !origin.IsActive || origin.CatalogGroupId != originGroup.Id)
            return Results.NotFound(new { code = "srm_legacy_record_not_found" });

        var srms = await queries.DispatchAsync(new GetCatalogItemsByGroupSlugQuery(Suppliers), ct);
        var match = srms.FirstOrDefault(x => LegacyLink(x) == legacyId);
        if (match is not null)
            return Results.Ok(new { supplierId = match.Id, alreadyImported = true });

        // Do not merge companies just because their names resemble each other.
        // Requires a human review where a provider already exists under another ID.
        if (srms.Any(x => string.Equals(x.Name, origin.Name, StringComparison.OrdinalIgnoreCase)))
            return Results.Conflict(new { code = "srm_supplier_name_collision_review_required" });

        var metadata = JsonSerializer.Serialize(new {
            supplierType = source == "carriers" ? "carrier" : "agent",
            legacyConfigId = origin.Id,
            legacyConfigGroup = source,
            legacyCode = origin.Code,
            migratedAtUtc = DateTime.UtcNow.ToString("O"),
        });
        // Existing Config carrier/agent records must remain available to Pricing.
        // This creates the audited SRM supplier with a stable back-reference.
        var request = new SrmRecordRequest(
            origin.Name, origin.Description, origin.Value ?? origin.Name,
            metadata, srms.Count + 1);
        return await CreateAsync(Suppliers, "Proveedores SRM", request,
            commands, groups, items, context, ct);
    }

    private static async Task<IResult> ReadAsync(
        string slug, IQueryDispatcher queries, CancellationToken ct)
    {
        var records = await queries.DispatchAsync(new GetCatalogItemsByGroupSlugQuery(slug), ct);
        return Results.Ok(ApiResponse<IReadOnlyCollection<CatalogItemDto>>.Ok(records));
    }

    private static async Task<IResult> CreateAsync(
        string slug, string groupName, SrmRecordRequest request,
        ICommandDispatcher commands, ICatalogGroupRepository groups,
        ICatalogItemRepository items, HttpContext context, CancellationToken ct)
    {
        if (slug == Suppliers) request = NormalizeSupplier(request);
        var invalid = await ValidateAsync(slug, request, groups, items, ct);
        if (invalid is not null) return invalid;

        var group = await groups.GetBySlugAsync(slug, ct);
        if (group is null)
        {
            // Only this predefined SRM catalog may be provisioned; the caller
            // cannot choose a slug or mutate arbitrary configuration.
            await commands.DispatchAsync(
                new CreateCatalogGroupCommand(
                    groupName, slug, "Datos independientes del módulo SRM",
                    null, false, context.GetCurrentUserId()), ct);
            group = await groups.GetBySlugAsync(slug, ct);
        }

        if (group is null || group.IsDeleted || !group.IsActive)
            return Results.Conflict(new { code = "srm_catalog_unavailable", slug });

        var result = await commands.DispatchAsync(
            new CreateCatalogItemCommand(
                group.Id,
                request.Name.Trim(),
                null,
                request.Description?.Trim(),
                request.Value?.Trim(),
                request.MetadataJson,
                request.SortOrder,
                false,
                context.GetCurrentUserId()),
            ct);
        return EndpointResults.FromResult(result, context);
    }

    private static async Task<IResult> UpdateSupplierAsync(
        Guid id, SrmRecordRequest request,
        ICommandDispatcher commands, ICatalogGroupRepository groups,
        ICatalogItemRepository items, HttpContext context, CancellationToken ct)
    {
        var group = await groups.GetBySlugAsync(Suppliers, ct);
        var existing = await items.GetByIdAsync(id, ct);
        if (group is null || existing is null || existing.IsDeleted ||
            existing.CatalogGroupId != group.Id)
            return Results.NotFound(new { code = "srm_supplier_not_found" });

        request = NormalizeSupplier(request);
        var invalid = await ValidateAsync(Suppliers, request, groups, items, ct);
        if (invalid is not null) return invalid;

        var result = await commands.DispatchAsync(
            new UpdateCatalogItemCommand(
                id, request.Name.Trim(), request.Description?.Trim(),
                request.Value?.Trim(), request.MetadataJson,
                request.SortOrder, context.GetCurrentUserId()), ct);
        return EndpointResults.FromResult(result, context);
    }

    // SRM deletion is logical: the Config command audits and publishes its domain event
    // through the existing outbox. Never delete linked history or encrypted bank records.
    private static async Task<IResult> DeleteSupplierAsync(
        Guid supplierId, IQueryDispatcher queries, ICommandDispatcher commands,
        ICatalogGroupRepository groups, ICatalogItemRepository items,
        ServiceDbContext db, IConfiguration configuration, HttpContext context, CancellationToken ct)
    {
        var group = await groups.GetBySlugAsync(Suppliers, ct);
        var supplier = await items.GetByIdAsync(supplierId, ct);
        if (group is null || supplier is null || supplier.IsDeleted ||
            supplier.CatalogGroupId != group.Id)
            return Results.NotFound(new { code = "srm_supplier_not_found" });
        if (supplier.IsSystem)
            return Results.Conflict(new { code = "srm_system_supplier_cannot_be_deleted" });

        foreach (var (slug, relation) in new[] {
            (Contracts, "contracts"), (Evaluations, "evaluations") })
        {
            var records = await queries.DispatchAsync(
                new GetCatalogItemsByGroupSlugQuery(slug), ct);
            if (records.Any(record => HasSupplierReference(record.MetadataJson, supplierId)))
                return Results.Conflict(new { code = "srm_supplier_has_dependencies", relation });
        }

        // Enqueue the dedicated, metadata-only SRM invalidation in the same
        // scoped DbContext before the logical delete command commits its UoW.
        // The change event never exposes supplier identities or bank details.
        if (ConfigRealtimeInvalidation.IsEnabled(configuration))
        {
            var eventId = Guid.NewGuid();
            var correlationId = Guid.NewGuid().ToString();
            db.OutboxMessages.Add(new OutboxMessage
            {
                EventId = eventId,
                EventType = ConfigRealtimeInvalidation.EventType("srm-supplier"),
                EventName = "srm.supplier.changed.v1",
                SourceService = "DholeConfigService",
                PayloadJson = ConfigRealtimeInvalidation.Serialize(
                    eventId, supplierId, "srm-supplier",
                    ConfigRealtimeInvalidation.NextVersionHint(), DateTimeOffset.UtcNow, correlationId),
                HeadersJson = null,
                CorrelationId = correlationId,
                Status = OutboxMessageStatus.Pending,
                RetryCount = 0,
                ErrorMessage = null,
                CreatedAtUtc = DateTime.UtcNow,
            });
        }

        var result = await commands.DispatchAsync(
            new DeleteCatalogItemCommand(supplierId, context.GetCurrentUserId()), ct);
        return EndpointResults.FromResult(result, context);
    }

    public static bool HasSupplierReference(string? metadataJson, Guid supplierId)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return false;
        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("supplierId", out var reference) &&
                reference.ValueKind == JsonValueKind.String &&
                Guid.TryParse(reference.GetString(), out var linkedId) &&
                linkedId == supplierId;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Enforce UPPER CASE on supplier text at the API boundary, not merely in the browser.</summary>
    private static SrmRecordRequest NormalizeSupplier(SrmRecordRequest request)
    {
        static string? Upper(string? value) => value?.Trim().ToUpperInvariant();
        try
        {
            if (JsonNode.Parse(request.MetadataJson ?? "{}") is not JsonObject metadata)
                return request;
            static void UpperField(JsonObject obj, string key)
            {
                if (obj[key] is JsonValue value && value.TryGetValue<string>(out var text))
                    obj[key] = text.Trim().ToUpperInvariant();
            }
            foreach (var field in new[] { "taxId", "companyPhone", "address",
                "economicActivityCode", "observations", "contactName" })
                UpperField(metadata, field);
            if (metadata["contacts"] is JsonArray contacts)
                foreach (var contact in contacts.OfType<JsonObject>())
                {
                    UpperField(contact, "name");
                    UpperField(contact, "role");
                }
            if (metadata["creditTerms"] is JsonObject terms)
            {
                UpperField(terms, "notes");
                UpperField(terms, "paymentConditions");
            }
            return request with { Name = Upper(request.Name) ?? "",
                Description = Upper(request.Description), Value = Upper(request.Value),
                MetadataJson = metadata.ToJsonString() };
        }
        catch (JsonException) { return request; }
    }

    private static async Task<IResult?> ValidateAsync(
        string slug, SrmRecordRequest request,
        ICatalogGroupRepository groups, ICatalogItemRepository items, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 220 ||
            request.Description?.Length > 300)
            return Results.BadRequest(new { code = "srm_invalid_record" });

        JsonDocument? doc = null;
        try
        {
            if (string.IsNullOrWhiteSpace(request.MetadataJson))
                return Results.BadRequest(new { code = "srm_metadata_required" });

            doc = JsonDocument.Parse(request.MetadataJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return Results.BadRequest(new { code = "srm_invalid_metadata" });

            var metadata = doc.RootElement;
            if (slug == Suppliers)
            {
                if (!metadata.TryGetProperty("supplierType", out var supplierType) ||
                    supplierType.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(supplierType.GetString()))
                    return Results.BadRequest(new { code = "srm_supplier_type_required" });
                if (metadata.TryGetProperty("countryId", out var countryId) &&
                    countryId.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                {
                    if (countryId.ValueKind != JsonValueKind.String ||
                        !Guid.TryParse(countryId.GetString(), out var parsedCountry))
                        return Results.BadRequest(new { code = "srm_invalid_country" });
                    var countryGroup = await groups.GetBySlugAsync("countries", ct);
                    var country = await items.GetByIdAsync(parsedCountry, ct);
                    if (countryGroup is null || country is null ||
                        country.IsDeleted || !country.IsActive ||
                        country.CatalogGroupId != countryGroup.Id)
                        return Results.BadRequest(new { code = "srm_invalid_country" });
                }
                if (metadata.TryGetProperty("shipmentModes", out var modes))
                {
                    if (modes.ValueKind != JsonValueKind.Array || modes.GetArrayLength() > 6)
                        return Results.BadRequest(new { code = "srm_invalid_shipment_modes" });
                    var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                        { "Fcl", "Lcl", "Ftl", "Ltl", "Air", "AirConsol" };
                    var chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var mode in modes.EnumerateArray())
                        if (mode.ValueKind != JsonValueKind.String ||
                            !allowed.Contains(mode.GetString() ?? "") ||
                            !chosen.Add(mode.GetString() ?? ""))
                            return Results.BadRequest(new { code = "srm_invalid_shipment_modes" });
                }

                if (metadata.TryGetProperty("contacts", out var contacts))
                {
                    if (contacts.ValueKind != JsonValueKind.Array || contacts.GetArrayLength() > 30)
                        return Results.BadRequest(new { code = "srm_invalid_contacts" });
                    foreach (var contact in contacts.EnumerateArray())
                    {
                        if (contact.ValueKind != JsonValueKind.Object)
                            return Results.BadRequest(new { code = "srm_invalid_contacts" });
                        foreach (var (field, limit) in new[] { ("name", 140), ("email", 180),
                            ("phone", 40), ("role", 100) })
                        {
                            if (contact.TryGetProperty(field, out var part) &&
                                part.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) &&
                                (part.ValueKind != JsonValueKind.String ||
                                 part.GetString()!.Length > limit))
                                return Results.BadRequest(new { code = "srm_invalid_contact_field", field });
                        }
                        if (!contact.TryGetProperty("name", out var contactName) ||
                            contactName.ValueKind != JsonValueKind.String ||
                            string.IsNullOrWhiteSpace(contactName.GetString()))
                            return Results.BadRequest(new { code = "srm_contact_name_required" });
                    }
                }
                // Bank account data is NEVER accepted in general catalog metadata.
                if (metadata.TryGetProperty("bankAccounts", out _) ||
                    metadata.TryGetProperty("bankAccount", out _) ||
                    metadata.TryGetProperty("iban", out _))
                    return Results.BadRequest(new { code = "srm_bank_data_requires_secure_endpoint" });
                if (metadata.TryGetProperty("financeContactId", out var financeId) &&
                    financeId.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                {
                    if (financeId.ValueKind != JsonValueKind.String ||
                        (financeId.GetString()?.Length ?? 0) > 64)
                        return Results.BadRequest(new { code = "srm_invalid_finance_contact" });
                    var chosen = financeId.GetString();
                    var matches = metadata.TryGetProperty("contacts", out var financeContacts) &&
                        financeContacts.ValueKind == JsonValueKind.Array &&
                        financeContacts.EnumerateArray().Any(c =>
                            c.ValueKind == JsonValueKind.Object &&
                            c.TryGetProperty("id", out var id) &&
                            id.ValueKind == JsonValueKind.String && id.GetString() == chosen);
                    if (!string.IsNullOrWhiteSpace(chosen) && !matches)
                        return Results.BadRequest(new { code = "srm_finance_contact_not_found" });
                }
                foreach (var (property, limit) in new[] {
                    ("companyPhone", 40), ("address", 500), ("economicActivityCode", 40),
                    ("observations", 4000), ("financeContactId", 64),
                    ("taxId", 80), ("website", 200), ("contactName", 140),
                    ("contactEmail", 180), ("contactPhone", 40) })
                {
                    if (metadata.TryGetProperty(property, out var value) &&
                        value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) &&
                        (value.ValueKind != JsonValueKind.String ||
                         value.GetString()!.Length > limit))
                        return Results.BadRequest(new { code = "srm_invalid_supplier_field", property });
                }
                return null;
            }

            if (!metadata.TryGetProperty("supplierId", out var supplierId) ||
                supplierId.ValueKind != JsonValueKind.String ||
                !Guid.TryParse(supplierId.GetString(), out var parsedId))
                return Results.BadRequest(new { code = "srm_supplier_required" });

            var supplierGroup = await groups.GetBySlugAsync(Suppliers, ct);
            var supplier = await items.GetByIdAsync(parsedId, ct);
            if (supplierGroup is null || supplier is null || supplier.IsDeleted ||
                !supplier.IsActive || supplier.CatalogGroupId != supplierGroup.Id)
                return Results.BadRequest(new { code = "srm_supplier_not_found" });

            if (slug == Evaluations)
            {
                if (!metadata.TryGetProperty("score", out var score) ||
                    score.ValueKind != JsonValueKind.Number ||
                    !score.TryGetInt32(out var value) || value is < 1 or > 5)
                    return Results.BadRequest(new { code = "srm_invalid_score" });
            }
            else if (slug == Contracts)
            {
                if (!metadata.TryGetProperty("expiresAt", out var expiry) ||
                    expiry.ValueKind != JsonValueKind.String ||
                    !DateOnly.TryParseExact(expiry.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    return Results.BadRequest(new { code = "srm_invalid_expiry" });
                if (metadata.TryGetProperty("paymentDays", out var days) &&
                    (days.ValueKind != JsonValueKind.Number ||
                     !days.TryGetInt32(out var count) || count < 0 || count > 365))
                    return Results.BadRequest(new { code = "srm_invalid_payment_days" });
                if (metadata.TryGetProperty("currencyCode", out var currency))
                {
                    var currencyValue = currency.ValueKind == JsonValueKind.String
                        ? currency.GetString()?.Trim() : null;
                    if (string.IsNullOrWhiteSpace(currencyValue) || currencyValue.Length > 12)
                        return Results.BadRequest(new { code = "srm_invalid_currency" });
                    var validCurrencies = await items.GetActiveByGroupSlugAsync("currencies", ct);
                    if (!validCurrencies.Any(x =>
                        string.Equals(x.Value, currencyValue, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(x.Code, currencyValue, StringComparison.OrdinalIgnoreCase)))
                        return Results.BadRequest(new { code = "srm_currency_not_in_config" });
                }
                foreach (var (property, limit) in new[] {
                    ("rateReference", 160), ("serviceCoverage", 180) })
                {
                    if (metadata.TryGetProperty(property, out var value) &&
                        value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) &&
                        (value.ValueKind != JsonValueKind.String ||
                         value.GetString()!.Length > limit))
                        return Results.BadRequest(new { code = "srm_invalid_contract_field", property });
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return Results.BadRequest(new { code = "srm_invalid_metadata" });
        }
        finally
        {
            doc?.Dispose();
        }
    }

    private sealed record SrmRecordRequest(
        string Name, string? Description, string? Value,
        string? MetadataJson, int SortOrder);
}
