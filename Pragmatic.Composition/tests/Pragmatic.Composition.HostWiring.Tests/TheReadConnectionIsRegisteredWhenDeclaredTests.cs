// Pragmatic.Composition.HostWiring.Tests - A database's read connection reaches the host's registration

using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Composition.HostWiring.Tests;

/// <summary>
///     <c>ReadConfigKey</c> (#1146) gives a database a connection for its reads. The host passes both keys to <c>AddReadConnection</c>, which
///     reads their values when the first context opens; a database that declares no read key gets no call, and reads its primary.
/// </summary>
/// <remarks>
///     That the call routes reads is the Showcase suite's to show (<c>ReadsOnTheReplicaTests</c>): here, only that the declaration reaches it,
///     through every arity of <c>[Include]</c>, as the migration key does (<see cref="TheMigrationRunsOverTheMigrationKeyTests" />).
/// </remarks>
public sealed class TheReadConnectionIsRegisteredWhenDeclaredTests
{
    private const string ConfigKey = "ConnectionStrings:App";
    private const string ReadKey = "ConnectionStrings:App:Read";

    private const string TwoArity = "[Include<LeaveModule, AppDatabase>]";
    private const string ThreeArity = "[Include<LeaveModule, AppDatabase, ExplicitLeaveDbContext>]";

    private static string Host(string include, string? readConfigKey) => $$"""
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore;
        using Pragmatic.Composition.Attributes;
        using Pragmatic.Composition.Database;
        using Pragmatic.Composition.Enums;
        using TimeOff.Leave;

        namespace TimeOff.Host;

        [PragmaticDatabase(Provider = DatabaseProvider.PostgreSql,
            ConfigKey = "{{ConfigKey}}"{{(readConfigKey is null ? "" : $", ReadConfigKey = \"{readConfigKey}\"")}})]
        public sealed class AppDatabase : PragmaticDatabase;

        public sealed class ExplicitLeaveDbContext(DbContextOptions<ExplicitLeaveDbContext> options)
            : DbContext(options);

        [Module]
        {{include}}
        public sealed class TimeOffHostModule;

        internal static class Program
        {
            private static Task Main(string[] args) => Task.CompletedTask;
        }
        """;

    /// <summary>The lines of the generated host that register a read connection.</summary>
    private static List<string> ReadConnectionLinesOf(string include, string? readConfigKey)
    {
        var (errors, generated) = ModuleAndHost.Generate(
            "TimeOff.Leave",
            [AModuleWithoutEntitiesOnADatabaseTests.ModuleWithoutEntities, AModuleWithoutEntitiesOnADatabaseTests.OneEntity],
            "TimeOff.Host",
            Host(include, readConfigKey));

        errors.Should().BeEmpty("the host has to compile, or the registration is text nobody runs");
        return generated.Values
            .SelectMany(source => source.Split('\n'))
            .Select(line => line.Trim())
            .Where(line => line.Contains("AddReadConnection(", StringComparison.Ordinal))
            .ToList();
    }

    [Theory]
    [InlineData(TwoArity)]
    [InlineData(ThreeArity)]
    public void ADeclaredReadKey_IsRegisteredWithThePrimarysKey(string include)
    {
        var lines = ReadConnectionLinesOf(include, ReadKey);

        lines.Should().ContainSingle();
        lines[0].Should().Contain($"services, \"{ConfigKey}\", \"{ReadKey}\"");
    }

    [Theory]
    [InlineData(TwoArity)]
    [InlineData(ThreeArity)]
    public void WithoutAReadKey_NothingIsRegistered(string include)
        => ReadConnectionLinesOf(include, readConfigKey: null).Should().BeEmpty();
}
