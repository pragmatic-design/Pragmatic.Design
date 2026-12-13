using Microsoft.CodeAnalysis;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>PragmaticNamingConvention</c> = <c>SnakeCase</c> on the Sql engine: the tables and columns it reads and writes are the ones EF Core's
///     branch describes for the migrator, line for line, so one database serves both engines whichever migrated it.
/// </summary>
public partial class TheSqlEnginesSchemaIsPragmaticsTests
{
    private static readonly Dictionary<string, string> SnakeCase = new() { ["PragmaticNamingConvention"] = "SnakeCase" };

    /// <summary>
    ///     A table and a column of each kind the convention names, and one of each a declaration names: a key, a domain key under a soft delete,
    ///     a value object, a reference, a declared table and column, two hierarchies in one table (one naming its discriminator), and a
    ///     many-to-many.
    /// </summary>
    private const string NamingConventionEntities = """
        global using System;
        global using System.Collections.Generic;
        using Pragmatic.Persistence.Entity;
        using System.ComponentModel.DataAnnotations.Schema;

        namespace Probe.Entities;

        [ValueObject]
        public partial record PostalAddress
        {
            public PostalAddress(string streetLine, string postCode) { StreetLine = streetLine; PostCode = postCode; }
            public string StreetLine { get; init; }
            public string PostCode { get; init; }
            private static PostalAddress Validate(string streetLine, string postCode) => new(streetLine, postCode);
        }

        [Entity]
        [SoftDelete]
        public partial class OrderLine : IEntity
        {
            [LogicKey] public string ProductCode { get; private set; } = "";
            [Column("SKU")] public string Sku { get; private set; } = "";
            public PostalAddress ShipTo { get; private set; } = new("", "");
        }

        [Entity]
        [Relation.ManyToOne<OrderLine>]
        public partial class Shipment : IEntity
        {
            public string TrackingCode { get; private set; } = "";
        }

        [Entity]
        [Table("LegacyNotes")]
        [Relation.ManyToMany<OrderLine>.WithNavigation("Lines")]
        public partial class Note : IEntity
        {
            public string NoteBody { get; private set; } = "";
        }

        [Entity]
        [Inheritance(InheritanceStrategy.Tph)]
        public partial class Fee : IEntity
        {
            public decimal GrossAmount { get; private set; }
        }

        [Entity]
        public partial class ServiceFee : Fee
        {
            public string ServiceName { get; private set; } = "";
        }

        [Entity]
        [Inheritance(InheritanceStrategy.Tph, DiscriminatorColumn = "PaymentKind")]
        public partial class Payment : IEntity
        {
            public decimal PaidAmount { get; private set; }
        }

        [Entity]
        public partial class CardPayment : Payment
        {
            public string CardHolder { get; private set; } = "";
        }
        """;

    /// <summary>
    ///     Under snake_case the Sql engine's schema is EF Core's: the same tables, columns, indexes and foreign keys, by the same names. A column
    ///     one branch named and the other did not would be a column one engine writes and the other cannot read.
    /// </summary>
    [Theory]
    [InlineData("PostgreSql")]
    [InlineData("SqlServer")]
    [InlineData("Sqlite")]
    public void UnderSnakeCase_TheSqlEnginesSchema_IsEfCoresBranch(string provider)
    {
        var efCore = Describe(EfCoreSchema(provider, NamingConventionEntities, SnakeCase)).ToList();
        var (sql, diagnostics) = SqlSchema(provider, NamingConventionEntities, SnakeCase);
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error || d.Id == "PRAG3027").Should().BeEmpty();
        var engine = Describe(sql).ToList();

        var differences = efCore.Except(engine).Select(l => "- " + l.Trim()).Concat(engine.Except(efCore).Select(l => "+ " + l.Trim())).ToList();
        foreach (var line in differences)
            output.WriteLine(line);
        differences.Should().BeEmpty();
    }

    /// <summary>
    ///     The control of the comparison above: both branches did rename, and kept what was declared. Two branches both left in PascalCase
    ///     would compare equal too.
    /// </summary>
    [Fact]
    public void UnderSnakeCase_TheSqlEngine_NamesTheDerivedColumns_AndKeepsTheDeclaredOnes()
    {
        var (sql, _) = SqlSchema("PostgreSql", NamingConventionEntities, SnakeCase);
        var engine = Describe(sql).ToList();

        string[] expected =
        [
            "column order_lines.persistence_id",
            "column order_lines.product_code",
            "column order_lines.SKU",
            "column order_lines.ship_to_street_line",
            "column order_lines.is_deleted",
            "index IX_order_lines_product_code (product_code) UNIQUE WHERE \"is_deleted\" = false",
            "column shipments.order_line_id",
            "fk FK_shipments_order_line_id_order_lines order_line_id -> order_lines.persistence_id",
            "column LegacyNotes.note_body",
            "column fees.discriminator",
            "column fees.service_name",
            "column payments.PaymentKind",
            "column payments.card_holder",
        ];
        foreach (var line in expected)
            engine.Should().Contain(l => l.Contains(line, StringComparison.Ordinal), line);
    }

    /// <summary>The same comparison without the property: what the convention changes is the names, not whether the branches agree.</summary>
    [Theory]
    [InlineData("PostgreSql")]
    [InlineData("SqlServer")]
    [InlineData("Sqlite")]
    public void WithoutTheProperty_TheSqlEnginesSchema_IsEfCoresBranch(string provider)
    {
        var efCore = Describe(EfCoreSchema(provider, NamingConventionEntities)).ToList();
        var engine = Describe(SqlSchema(provider, NamingConventionEntities).Schema).ToList();

        var differences = efCore.Except(engine).Select(l => "- " + l.Trim()).Concat(engine.Except(efCore).Select(l => "+ " + l.Trim())).ToList();
        foreach (var line in differences)
            output.WriteLine(line);
        differences.Should().BeEmpty();
    }

    /// <summary>The convention by default is none: the same entities, without the property, keep the names they had.</summary>
    [Fact]
    public void WithoutTheProperty_TheSqlEngine_KeepsTheNamesItHad()
    {
        var engine = Describe(SqlSchema("PostgreSql", NamingConventionEntities).Schema).ToList();

        engine.Should().Contain(l => l.Contains("column OrderLines.ProductCode", StringComparison.Ordinal));
        engine.Should().Contain(l => l.Contains("column Shipments.OrderLineId", StringComparison.Ordinal));
    }
}
