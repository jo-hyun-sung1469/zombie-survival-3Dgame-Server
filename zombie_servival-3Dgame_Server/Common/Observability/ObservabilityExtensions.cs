using System.Text;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using zombie_survival_3Dgame_Server.Options;

namespace zombie_survival_3Dgame_Server.Common.Observability;

public static class ObservabilityExtensions
{
    public static IHostApplicationBuilder AddGameObservability(this IHostApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection(ObservabilityOptions.SectionName)
            .Get<ObservabilityOptions>() ?? new ObservabilityOptions();
        if (!settings.Enabled) return builder;
        var validation = new ObservabilityOptionsValidator(builder.Environment).Validate(null, settings);
        if (validation.Failed)
            throw new OptionsValidationException(ObservabilityOptions.SectionName, typeof(ObservabilityOptions), validation.Failures);

        var resource = ResourceBuilder.CreateEmpty()
            .AddTelemetrySdk()
            .AddService(settings.ServiceName, serviceNamespace: "zombie-survival")
            .AddAttributes([new KeyValuePair<string, object>("deployment.environment", builder.Environment.EnvironmentName)]);

        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => tracing
                .SetResourceBuilder(resource)
                .SetSampler(new TraceIdRatioBasedSampler(settings.TraceSampleRatio))
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !IsHealthProbe(context.Request.Path))
                .AddSource("MySqlConnector")
                .AddProcessor(new TelemetryTracePrivacyProcessor())
                .AddOtlpExporter("GrafanaTraces", options => ConfigureExporter(options, settings, "traces")))
            .WithMetrics(metrics => metrics
                .SetResourceBuilder(resource)
                .AddAspNetCoreInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter("Microsoft.AspNetCore.Server.Kestrel", "Microsoft.AspNetCore.RateLimiting", "MySqlConnector")
                .AddView("http.server.request.duration", new ExplicitBucketHistogramConfiguration
                {
                    Boundaries = [0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.25, 0.5, 0.75, 1, 2.5, 5, 7.5, 10],
                    TagKeys = ["http.request.method", "http.response.status_code", "http.route", "error.type"]
                })
                .AddView("http.server.active_requests", new MetricStreamConfiguration
                    { TagKeys = ["http.request.method"] })
                .AddView(instrument => instrument.Meter.Name == "MySqlConnector"
                    ? new MetricStreamConfiguration { TagKeys = ["state"] } : null)
                .AddOtlpExporter("GrafanaMetrics", (options, reader) =>
                {
                    ConfigureExporter(options, settings, "metrics");
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = 30_000;
                }));

        builder.Logging.AddFilter<OpenTelemetryLoggerProvider>((_, level) => level >= LogLevel.Warning);
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.SetResourceBuilder(resource);
            logging.IncludeScopes = false;
            logging.ParseStateValues = true;
            logging.IncludeFormattedMessage = false;
            logging.AddProcessor(new TelemetryLogPrivacyProcessor());
            logging.AddOtlpExporter("GrafanaLogs", options => ConfigureExporter(options, settings, "logs"));
        });
        return builder;
    }

    private static bool IsHealthProbe(PathString path) =>
        path.Equals("/health", StringComparison.OrdinalIgnoreCase)
        || path.Equals("/live", StringComparison.OrdinalIgnoreCase);

    private static void ConfigureExporter(OtlpExporterOptions options, ObservabilityOptions settings, string signal)
    {
        options.Endpoint = new Uri(settings.Endpoint.TrimEnd('/') + "/v1/" + signal);
        options.Protocol = OtlpExportProtocol.HttpProtobuf;
        options.TimeoutMilliseconds = 5_000;
        options.Headers = settings.Credential.Length == 0 ? string.Empty
            : "Authorization=Basic " + Convert.ToBase64String(
                Encoding.UTF8.GetBytes(settings.InstanceId + ":" + settings.Credential));
    }
}
