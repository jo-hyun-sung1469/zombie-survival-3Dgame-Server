using System.Net;
using Microsoft.Extensions.Options;

namespace zombie_survival_3Dgame_Server.Options;

public sealed class ObservabilityOptions
{
    public const string SectionName = "Observability";
    public bool Enabled { get; init; }
    public string Endpoint { get; init; } = string.Empty;
    public string InstanceId { get; init; } = string.Empty;
    public string Credential { get; init; } = string.Empty;
    public string ServiceName { get; init; } = "zombie-survival-server";
    public double TraceSampleRatio { get; init; } = 0.1;

    public static bool IsLocalEndpoint(Uri uri) =>
        uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(uri.Host, out var address) && IPAddress.IsLoopback(address));
}

public sealed class ObservabilityOptionsValidator(IHostEnvironment environment) : IValidateOptions<ObservabilityOptions>
{
    public ValidateOptionsResult Validate(string? name, ObservabilityOptions options)
    {
        if (!options.Enabled) return ValidateOptionsResult.Success;
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(options.ServiceName) || options.ServiceName.Length > 100)
            errors.Add("Observability:ServiceName must contain 1 to 100 characters.");
        if (!double.IsFinite(options.TraceSampleRatio) || options.TraceSampleRatio is < 0 or > 1)
            errors.Add("Observability:TraceSampleRatio must be between 0 and 1.");

        if (!Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint)
            || !string.IsNullOrEmpty(endpoint.UserInfo) || !string.IsNullOrEmpty(endpoint.Query)
            || !string.IsNullOrEmpty(endpoint.Fragment) || endpoint.AbsolutePath.Contains("/v1/", StringComparison.Ordinal))
            errors.Add("Observability:Endpoint must be an OTLP base URL without credentials, query, fragment or signal path.");
        else if (ObservabilityOptions.IsLocalEndpoint(endpoint) && !environment.IsProduction())
        {
            if (endpoint.Scheme != Uri.UriSchemeHttp || options.InstanceId.Length != 0 || options.Credential.Length != 0)
                errors.Add("Local OTLP verification requires HTTP with no cloud credentials.");
        }
        else
        {
            if (endpoint.Scheme != Uri.UriSchemeHttps
                || !endpoint.Host.EndsWith(".grafana.net", StringComparison.OrdinalIgnoreCase))
                errors.Add("Observability:Endpoint must use the Grafana Cloud HTTPS OTLP gateway.");
            if (string.IsNullOrWhiteSpace(options.InstanceId) || !options.InstanceId.All(char.IsAsciiDigit)
                || string.IsNullOrWhiteSpace(options.Credential))
                errors.Add("Grafana Cloud requires its OTLP instance ID and ingestion credential.");
        }
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
