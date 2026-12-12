using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pragmatic.Composition.Hosting;
using Pragmatic.Telemetry;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Composition.Tests.Hosting;

/// <summary>
///     In Development without an OTLP endpoint, one log call is one line on the console. The telemetry added OpenTelemetry's console
///     exporter for logs beside the console logging provider every host already has, so every entry was printed twice, and the trace
///     and metric exporters dumped a span per request and the meters periodically on the same console.
/// </summary>
public sealed class OneLogCallIsOneConsoleLineInDevelopmentTests
{
    private readonly string _marker = Guid.NewGuid().ToString("N");

    [Fact]
    public void InDevelopment_WithoutOtlp_OneLogCall_IsOneConsoleLine()
    {
        var lines = WhatTheConsoleShows(new TelemetryOptions());

        lines.Where(line => line.Contains(_marker, StringComparison.Ordinal)).Should().ContainSingle(
            "the console logging provider writes the entry, and nothing else repeats it");
    }

    /// <summary>The control: the option that asks for the console exporters brings them back, so the capture does see them.</summary>
    [Fact]
    public void WithTheConsoleExporterAskedFor_TheLogExporterWritesTheEntryToo()
    {
        var lines = WhatTheConsoleShows(new TelemetryOptions { ConsoleExporter = true });

        lines.Should().Contain(line => line.StartsWith("LogRecord.FormattedMessage:", StringComparison.Ordinal)
                                       && line.Contains(_marker, StringComparison.Ordinal));
    }

    // A Development host's logging: Microsoft's console, as WebApplication.CreateBuilder registers it, then the telemetry.
    private List<string> WhatTheConsoleShows(TelemetryOptions options)
    {
        using var capture = new StringWriter();
        var original = Console.Out;
        Console.SetOut(capture);
        try
        {
            var services = new ServiceCollection();
            services.AddLogging(logging => logging.AddConsole());
            services.AddPragmaticTelemetry(options, isDevelopment: true, serviceName: "console-test");

            // Disposing the container drains Microsoft's console queue, which it writes from a thread of its own.
            using (var provider = services.BuildServiceProvider())
                provider.GetRequiredService<ILoggerFactory>().CreateLogger("Test.Category").LogWarning("Probe {Marker}", _marker);
        }
        finally
        {
            Console.SetOut(original);
        }

        return capture.ToString().Split(["\r\n", "\r", "\n"], StringSplitOptions.RemoveEmptyEntries).ToList();
    }
}
