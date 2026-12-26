using System.Diagnostics;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;
using zombie_survival_3Dgame_Server.Common.Observability;

namespace zombie_survival_3Dgame_Server.Tests.Common;

public sealed class TelemetryPrivacyTests
{
    private const string SensitiveValue = "example-telemetry-sensitive-data";

    [Fact]
    public void OnEnd_RequestTrace_RemovesQuerySqlAndIdentity()
    {
        // Given
        using var activity = new Activity(SensitiveValue).Start();
        activity.SetTag("http.request.method", "GET");
        activity.SetTag("http.route", "api/player/stats/me");
        activity.SetTag("http.response.status_code", 200);
        activity.SetTag("url.full", "https://example.invalid/?email=" + SensitiveValue);
        activity.SetTag("db.statement", "SELECT '" + SensitiveValue + "'");
        activity.SetTag("enduser.id", SensitiveValue);

        // When
        new TelemetryTracePrivacyProcessor().OnEnd(activity);

        // Then
        activity.DisplayName.Should().Be("GET api/player/stats/me");
        activity.GetTagItem("http.response.status_code").Should().Be(200);
        activity.TagObjects.Should().HaveCount(3);
        activity.TagObjects.Should().NotContain(x => Equals(x.Value, SensitiveValue));
    }

    [Fact]
    public void OnEnd_RequestContext_RemovesBaggageTraceStateAndErrorMessage()
    {
        // Given
        using var activity = new Activity("request").Start();
        activity.TraceStateString = "account=" + SensitiveValue;
        activity.AddBaggage("email", SensitiveValue);
        activity.SetStatus(ActivityStatusCode.Error, SensitiveValue);

        // When
        new TelemetryTracePrivacyProcessor().OnEnd(activity);

        // Then
        activity.TraceStateString.Should().BeNull();
        activity.Baggage.Should().BeEmpty();
        activity.Status.Should().Be(ActivityStatusCode.Error);
        activity.StatusDescription.Should().BeNullOrEmpty();
    }

    [Fact]
    public void OnEnd_ExceptionEvent_DoesNotReachBatchExporter()
    {
        // Given
        var exported = new List<Activity>();
        using var source = new ActivitySource("privacy-tests-" + Guid.NewGuid());
        using var provider = Sdk.CreateTracerProviderBuilder().AddSource(source.Name)
            .SetSampler(new AlwaysOnSampler())
            .AddProcessor(new TelemetryTracePrivacyProcessor())
            .AddProcessor(new BatchActivityExportProcessor(new TraceCapture(exported)))
            .Build();
        using (var activity = source.StartActivity("request") ?? throw new InvalidOperationException())
            activity.AddEvent(new ActivityEvent("exception", tags: new ActivityTagsCollection
                { { "exception.message", SensitiveValue } }));

        // When
        var flushed = provider.ForceFlush();

        // Then
        flushed.Should().BeTrue();
        exported.Should().BeEmpty();
    }

    [Fact]
    public void OnEnd_Log_RemovesFormattedStateExceptionAndEventName()
    {
        // Given
        var exported = new List<LogSnapshot>();
        using var factory = LoggerFactory.Create(builder => builder.AddOpenTelemetry(options =>
        {
            options.IncludeScopes = false;
            options.ParseStateValues = true;
            options.IncludeFormattedMessage = true;
            options.AddProcessor(new TelemetryLogPrivacyProcessor());
            options.AddProcessor(new SimpleLogRecordExportProcessor(new LogCapture(exported)));
        }));
        var logger = factory.CreateLogger<TelemetryPrivacyTests>();

        // When
        logger.LogError(new EventId(42, SensitiveValue), new InvalidOperationException(SensitiveValue),
            "Sensitive {Email} {Credential}", SensitiveValue, SensitiveValue);

        // Then
        exported.Should().ContainSingle();
        var item = exported.Single();
        item.Body.Should().Be("Application event");
        item.Formatted.Should().BeNull();
        item.Exception.Should().BeNull();
        item.Attributes.Should().ContainSingle().Which.Should().Be(
            new KeyValuePair<string, object?>("exception.type", typeof(InvalidOperationException).FullName));
    }

    private sealed class TraceCapture(List<Activity> output) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var activity in batch) output.Add(activity);
            return ExportResult.Success;
        }
    }

    private sealed record LogSnapshot(string? Body, string? Formatted, Exception? Exception,
        KeyValuePair<string, object?>[] Attributes);

    private sealed class LogCapture(List<LogSnapshot> output) : BaseExporter<LogRecord>
    {
        public override ExportResult Export(in Batch<LogRecord> batch)
        {
            foreach (var record in batch)
                output.Add(new LogSnapshot(record.Body, record.FormattedMessage, record.Exception,
                    record.Attributes?.ToArray() ?? []));
            return ExportResult.Success;
        }
    }
}
