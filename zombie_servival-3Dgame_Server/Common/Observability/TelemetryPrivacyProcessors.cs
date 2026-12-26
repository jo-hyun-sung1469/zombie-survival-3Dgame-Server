using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace zombie_survival_3Dgame_Server.Common.Observability;

public sealed class TelemetryTracePrivacyProcessor : BaseProcessor<Activity>
{
    private static readonly HashSet<string> AllowedTags = new(StringComparer.Ordinal)
    {
        "http.request.method", "http.response.status_code", "http.route",
        "network.protocol.name", "network.protocol.version", "db.system", "db.system.name",
        "db.operation.name", "db.response.status_code", "error.type"
    };

    public override void OnEnd(Activity activity)
    {
        // Activity events and links cannot be removed through its public API.
        // Drop such spans before the batch exporter rather than exporting raw exception data.
        if (activity.Events.Any() || activity.Links.Any())
            activity.ActivityTraceFlags &= ~ActivityTraceFlags.Recorded;

        foreach (var tag in activity.TagObjects.ToArray())
            if (!AllowedTags.Contains(tag.Key)) activity.SetTag(tag.Key, null);
        foreach (var item in activity.Baggage.ToArray()) activity.SetBaggage(item.Key, null);
        activity.TraceStateString = null;
        activity.SetStatus(activity.Status);

        activity.DisplayName = activity.Source.Name == "MySqlConnector"
            ? activity.OperationName switch
            {
                "Open" => "MySQL Open", "Execute" => "MySQL Execute",
                "Commit" => "MySQL Commit", "Rollback" => "MySQL Rollback", _ => "MySQL operation"
            }
            : $"{activity.GetTagItem("http.request.method") ?? "HTTP"} {activity.GetTagItem("http.route") ?? "unmatched"}";
    }
}

public sealed class TelemetryLogPrivacyProcessor : BaseProcessor<LogRecord>
{
    public override void OnEnd(LogRecord record)
    {
        var exceptionType = record.Exception?.GetType().FullName;
        record.Body = "Application event";
        record.FormattedMessage = null;
        record.Exception = null;
        record.TraceState = null;
        record.EventId = new EventId(record.EventId.Id);
        record.Attributes = exceptionType is null
            ? Array.Empty<KeyValuePair<string, object?>>()
            : [new("exception.type", exceptionType)];
    }
}
