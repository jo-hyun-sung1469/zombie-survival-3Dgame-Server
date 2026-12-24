using FluentAssertions;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using zombie_survival_3Dgame_Server.Options;

namespace zombie_survival_3Dgame_Server.Tests.Options;

public sealed class ObservabilityOptionsTests
{
    [Theory]
    [InlineData("https://otlp-example.grafana.net/otlp", "Production", "123", "example-credential", true)]
    [InlineData("http://otlp-example.grafana.net/otlp", "Production", "123", "example-credential", false)]
    [InlineData("https://example.invalid/otlp", "Production", "123", "example-credential", false)]
    [InlineData("https://otlp-example.grafana.net/otlp", "Production", "", "", false)]
    [InlineData("https://otlp-example.grafana.net/otlp", "Production", "abc", "example-credential", false)]
    [InlineData("https://otlp-example.grafana.net/otlp?token=example", "Production", "123", "example-credential", false)]
    [InlineData("https://otlp-example.grafana.net/otlp/v1/traces", "Production", "123", "example-credential", false)]
    [InlineData("http://127.0.0.1:4318", "Development", "", "", true)]
    [InlineData("http://localhost:4318", "Development", "", "", true)]
    [InlineData("http://[::1]:4318", "Development", "", "", true)]
    [InlineData("http://127.0.0.1:4318", "Production", "", "", false)]
    [InlineData("http://127.0.0.1:4318", "Development", "123", "example-credential", false)]
    public void Validate_EndpointAndCredentialBoundary_EnforcesSafeTransport(
        string endpoint, string environmentName, string instanceId, string credential, bool expected)
    {
        // Given
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        var validator = new ObservabilityOptionsValidator(environment);
        var options = new ObservabilityOptions
        {
            Enabled = true, Endpoint = endpoint, InstanceId = instanceId, Credential = credential
        };

        // When
        var result = validator.Validate(null, options);

        // Then
        result.Succeeded.Should().Be(expected);
    }

    [Fact]
    public void Validate_Disabled_DoesNotRequireCloudAccount()
    {
        // Given
        var validator = new ObservabilityOptionsValidator(Substitute.For<IHostEnvironment>());

        // When
        var result = validator.Validate(null, new ObservabilityOptions());

        // Then
        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Validate_InvalidSamplingRatio_Fails(double ratio)
    {
        // Given
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Development");
        var validator = new ObservabilityOptionsValidator(environment);

        // When
        var result = validator.Validate(null, new ObservabilityOptions
            { Enabled = true, Endpoint = "http://localhost:4318", TraceSampleRatio = ratio });

        // Then
        result.Failed.Should().BeTrue();
    }
}
