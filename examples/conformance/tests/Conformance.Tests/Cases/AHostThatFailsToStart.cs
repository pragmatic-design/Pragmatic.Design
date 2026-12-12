using Conformance.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Conformance.Tests.Cases;

/// <summary>
///     A host that fails to start under a test server fails the test, promptly, with its own exception.
/// </summary>
/// <remarks>
///     <para>
///         Outside a test the generated entry catches a startup failure and serves the maintenance page instead.
///         Under <c>WebApplicationFactory</c> that page is a second application on a real socket, which the test
///         cannot reach, while the factory waits for the first one to start: the test hung. The host now
///         recognises the test server itself — and <see cref="ConformanceWebFactory" />, like every factory in the
///         repository, no longer switches the page off by hand.
///     </para>
///     <para>
///         The failure is a startup filter that throws: it is resolved when the host starts, inside the entry's
///         try, the same place a failed migration lands.
///     </para>
/// </remarks>
public class AHostThatFailsToStart(PostgresFixture fixture) : E2ETestBase(fixture)
{
    private const string Marker = "the start failed on purpose 5307";

    [Fact]
    public async Task UnderATestServer_FailsTheTestWithItsException_InsteadOfHanging()
    {
        var factory = new ConformanceWebFactory(Fixture.ConnectionString,
            services => services.AddTransient<IStartupFilter>(_ => throw new InvalidOperationException(Marker)));

        var start = Task.Run(() => factory.CreateClient());
        var first = await Task.WhenAny(start, Task.Delay(TimeSpan.FromSeconds(90)));

        // Not disposed when it hung: disposing a factory whose host never started would hang the same way.
        first.Should().BeSameAs(start, "a host that cannot start must fail the test, not leave it waiting");

        var failure = await Record.ExceptionAsync(() => start);
        await factory.DisposeAsync();

        failure.Should().NotBeNull();
        failure!.ToString().Should().Contain(Marker);
    }
}
