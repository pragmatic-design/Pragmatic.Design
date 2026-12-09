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
}
