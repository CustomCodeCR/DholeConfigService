using System.Text.Json;
using CustomCodeFramework.Messaging.Outbox;
using Microsoft.Extensions.Configuration;

namespace Dhole.Config.Persistence.Messaging;

/// <summary>Internal dirty-record hints only; never export catalog metadata or bank records.</summary>
public static class ConfigAnalyticsChange
{
    public const string EventName = "config.analytics.record.changed.v1";
    public const string StreamName = "dhole.analytics.ingestion.events";
    public const string EnableKey = "Analytics:ChangeProducer:Enabled";

    public static bool IsEnabled(IConfiguration? configuration) =>
        string.Equals(configuration?[EnableKey], "true", StringComparison.OrdinalIgnoreCase);

    public static OutboxMessage Create(string kind, Guid id, string action, DateTimeOffset occurredAtUtc)
    {
        if (kind is not ("catalog-group" or "catalog-item" or "supplier-route" or "supplier-followup" or "supplier-route-audit") ||
            id == Guid.Empty || action is not ("created" or "updated" or "deleted") ||
            occurredAtUtc.Offset != TimeSpan.Zero || occurredAtUtc == default)
            throw new ArgumentException("Invalid Config analytics change.");
        var eventId = Guid.NewGuid();
        return new OutboxMessage
        {
            EventId = eventId, EventName = EventName, EventType = EventName,
            SourceService = "DholeConfigService", CorrelationId = eventId.ToString("D"),
            Status = OutboxMessageStatus.Pending, RetryCount = 0, CreatedAtUtc = occurredAtUtc.UtcDateTime,
            PayloadJson = JsonSerializer.Serialize(new
            {
                eventId, sourceService = "DholeConfigService", eventName = EventName,
                schemaVersion = 1, occurredAtUtc, entityKind = kind, recordId = id, action
            })
        };
    }

    public static string ResolveStream(IConfiguration configuration)
    {
        var target = configuration["Redis:AnalyticsIngestion:StreamName"] ?? StreamName;
        if (string.IsNullOrWhiteSpace(target) ||
            target == configuration["Redis:Streams:DefaultStreamName"] ||
            target is "dhole.config.realtime.v1" or "dhole.config.events" or "dhole.auth.events" or
                "dhole.audit.events" or "dhole.notifications.events" or "dhole.pricing.events" or "dhole.operations.events")
            throw new InvalidOperationException("Analytics requires an isolated ingestion stream.");
        return target;
    }
}
