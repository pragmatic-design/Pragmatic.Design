using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     An <c>[OptionSet]</c> column holds the key: text of 64 in the migration schema, as the EF Core configuration converts it, and its
///     <c>[DefaultValue]</c> is the key too. A plain enum beside it stays an integer.
/// </summary>
public partial class TheSqlEnginesSchemaIsPragmaticsTests
{
    private const string OptionSetEntity = """
        global using System;
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Persistence.OptionSets;

        namespace Probe.Entities;

        [OptionSet]
        public enum ParcelState { Packed = 0, [Option("on-the-road")] Shipped = 1 }

        public enum Priority { Low, High }

        [Entity]
        [Inheritance(InheritanceStrategy.Tph, DiscriminatorColumn = "Kind")]
        public partial class Parcel : IEntity
        {
            [DefaultValue(ParcelState.Shipped)] public ParcelState State { get; set; }
            public ParcelState? Previous { get; set; }
            public Priority Level { get; set; }
            [DefaultValue("none")] public string Note { get; set; } = "none";
            [DefaultValue(true)] public bool Insured { get; set; } = true;
        }

        [Entity]
        public partial class ReturnedParcel : Parcel
        {
            public ParcelState Returned { get; set; }
        }
        """;

    [Theory]
    [InlineData("PostgreSql", "varchar(64)", "integer")]
    [InlineData("SqlServer", "nvarchar(64)", "int")]
    public void AnOptionSetColumn_HoldsTheKey(string provider, string text, string integer)
    {
        var columns = Describe(EfCoreSchema(provider, OptionSetEntity)).Where(l => l.Contains("column Parcels.", StringComparison.Ordinal)).ToList();
        foreach (var line in columns)
            output.WriteLine(line);

        columns.Should().Contain($"  column Parcels.State {text} NOT NULL DEFAULT 'on-the-road'");
        columns.Should().Contain($"  column Parcels.Previous {text} NULL");
        columns.Should().Contain($"  column Parcels.Returned {text} NULL", "a derived type's option set is merged into the root's table as a key too");
        columns.Should().Contain($"  column Parcels.Level {integer} NOT NULL", "the control: a plain enum keeps its number");
    }

    /// <summary>
    ///     The Sql engine stores the key too, in the same column EF Core's branch describes. Its default as well: the engine's schema wrote no
    ///     <c>[DefaultValue]</c> at all, a string's and a boolean's included, while EF Core's wrote each.
    /// </summary>
    [Theory]
    [InlineData("PostgreSql")]
    [InlineData("SqlServer")]
    public void AnOptionSetColumn_IsTheSameOnBothBranches(string provider)
    {
        var efCore = Describe(EfCoreSchema(provider, OptionSetEntity)).ToList();
        var (sql, diagnostics) = SqlSchema(provider, OptionSetEntity, SqlOptionSetConverter);
        var engine = Describe(sql).ToList();
        foreach (var line in engine.Where(l => l.Contains("Parcels.", StringComparison.Ordinal)))
            output.WriteLine(line);

        diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Should().BeEmpty();
        engine.Should().Contain(l => l.StartsWith("  column Parcels.State ", StringComparison.Ordinal) && l.Contains("(64)", StringComparison.Ordinal));
        efCore.Except(engine).Concat(engine.Except(efCore)).Should().BeEmpty();
    }

    /// <summary>Pragmatic.Persistence.Sql's converter, as the package declares it: the bridge cannot be among this suite's references (see the project file).</summary>
    private const string SqlOptionSetConverter = """
        namespace Pragmatic.Persistence.Sql
        {
            public sealed class SqlOptionSet<TEnum, TOptions> : Pragmatic.Persistence.Sql.Conversion.ISqlConverter<TEnum, string>
                where TEnum : struct, System.Enum
                where TOptions : Pragmatic.Persistence.OptionSets.IOptionSet<TEnum>
            {
                public static string ToStore(TEnum value) => TOptions.ToKey(value);
                public static TEnum FromStore(string value) => TOptions.TryFromKey(value, out var result) ? result : throw new System.InvalidOperationException();
            }
        }
        """;
}
