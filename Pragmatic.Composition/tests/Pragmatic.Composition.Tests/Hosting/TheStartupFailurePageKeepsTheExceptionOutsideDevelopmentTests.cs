using System.Net;
using Pragmatic.Composition.Hosting;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Composition.Tests.Hosting;

/// <summary>
///     The page a host serves after a failed start is anonymous, so outside Development it says that the start
///     failed and nothing of why.
/// </summary>
/// <remarks>
///     A startup message carries what the start was reaching for: a path, a host name, a piece of a connection
///     string. The marker stands for it, in the message and in the inner message.
/// </remarks>
public sealed class TheStartupFailurePageKeepsTheExceptionOutsideDevelopmentTests
{
    // Plain letters and digits: a character JSON escapes would make a NotContain pass for the wrong reason.
    private const string Marker = "dbsecretinternal4412";
    private const string InnerMarker = "tenantvault7741";

    private static readonly Exception Failure =
        new InvalidOperationException($"Could not connect: {Marker}", new IOException($"Missing {InnerMarker}"));

    [Theory]
    [InlineData("/health")]
    [InlineData("/maintenance")]
    public async Task InProduction_TheExceptionsTextIsNotInTheAnswer(string path)
    {
        var (status, body) = await MaintenanceRequest.ToTheStartupFailurePage(
            Failure, new MaintenanceModeOptions(), isDevelopment: false, "GET", path, IPAddress.Parse("203.0.113.7"));

        status.Should().Be(503);
        body.Should().NotContain(Marker);
        body.Should().NotContain(InnerMarker);
    }

    /// <summary>Development keeps what a developer reads the page for.</summary>
    [Theory]
    [InlineData("/health")]
    [InlineData("/maintenance")]
    public async Task InDevelopment_TheExceptionsTextIsInTheAnswer(string path)
    {
        var (status, body) = await MaintenanceRequest.ToTheStartupFailurePage(
            Failure, new MaintenanceModeOptions(), isDevelopment: true, "GET", path, IPAddress.Loopback);

        status.Should().Be(503);
        body.Should().Contain(Marker);
    }

    /// <summary>The switch that already shows the stack shows the message too, in any environment.</summary>
    [Fact]
    public async Task WithDiagnosticsSwitchedOn_TheMaintenancePageShowsBothMessages()
    {
        var (_, body) = await MaintenanceRequest.ToTheStartupFailurePage(
            Failure, new MaintenanceModeOptions { IncludeStackTrace = true }, isDevelopment: false,
            "GET", "/maintenance", IPAddress.Parse("203.0.113.7"));

        body.Should().Contain(Marker);
        body.Should().Contain(InnerMarker);
    }
}
