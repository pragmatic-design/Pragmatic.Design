using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>[GridExport]</c> and <c>[Importable]</c> (#1142) at build: what cannot be generated is reported (PRAG0759–PRAG0763), each with its
///     control where the same source with the cause taken away is silent, and a declaration that can be generated adds its permission.
/// </summary>
/// <remarks>
///     What an export writes and an import creates is proved on the Showcase host, on all three engines (<c>GridExportTests</c>,
///     <c>EntityImportTests</c>); these pin the decisions taken at compile time. The compilation references neither Pragmatic.Documents.Csv nor
///     Pragmatic.Jobs, which PRAG0760 and PRAG0763 are about.
/// </remarks>
public class AnExportOrImportIsGeneratedOrReportedTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.IEntity>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Query.Attributes.GridExportAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Actions.Mutation.Mutation<>)),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Specification.Spec<>)),
        GeneratorTestHelper.FromType<Pragmatic.Result.IError>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Result.Result<,>)),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
    ];

    private static string ACustomer(string attributes) => $$"""
        [Entity]
        {{attributes}}
        public partial class Customer : IEntity
        {
            public string Name { get; set; } = "";
        }

        [Pragmatic.Actions.Mutation.Mutation(Mode = Pragmatic.Actions.Mutation.MutationMode.Create)]
        public partial class CreateCustomerMutation : Pragmatic.Actions.Mutation.Mutation<Customer>
        {
            public required string Name { get; init; }
        }
        """;

    private static string Source(string declarations, string onTheEntity = "") => $$"""
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Persistence.Interchange;
        using Pragmatic.Persistence.Query.Attributes;

        namespace Shop
        {
            [Boundary]
            public partial class ShopBoundary;
        }

        namespace Shop.Entities
        {
            {{ACustomer(onTheEntity)}}

            {{declarations}}
        }
        """;

    private static SourceGenRunResult Run(string declarations, string onTheEntity = "")
        => GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source(declarations, onTheEntity), References);

    private static Diagnostic[] Reported(string declarations, string id, string onTheEntity = "")
        => GeneratorTestHelper.GetGeneratorDiagnostics(Run(declarations, onTheEntity), id).ToArray();

    [Fact]
    public void GridExport_OnAClassThatIsNotAGrid_IsReported()
    {
        var reported = Reported("""
            [GridExport(InterchangeFormat.Json)]
            public partial class CustomerList;
            """, "PRAG0759");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'CustomerList'");
        reported[0].Severity.Should().Be(DiagnosticSeverity.Error);
    }

    /// <summary>The control: on a DevExpress grid of the entity the export is generated, and nothing is reported.</summary>
    [Fact]
    public void GridExport_OnADevExpressGridOfTheEntity_IsGenerated()
    {
        var result = Run("""
            [GridAdapter<Customer>(Framework = GridFramework.DevExpress)]
            [GridExport(InterchangeFormat.Json)]
            public partial class CustomerGrid;
            """);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG07").Should().BeEmpty();
        GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result).Keys.Should().Contain(k => k.Contains("ExportCustomerAction"));
    }

    [Fact]
    public void AFormatWhosePackageIsNotReferenced_IsReported()
    {
        var reported = Reported("""
            [GridAdapter<Customer>(Framework = GridFramework.DevExpress)]
            [GridExport(InterchangeFormat.Json | InterchangeFormat.Csv)]
            public partial class CustomerGrid;
            """, "PRAG0760");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("Pragmatic.Documents.Csv");
        reported[0].Severity.Should().Be(DiagnosticSeverity.Warning);
    }

    /// <summary>The control: JSON needs no package.</summary>
    [Fact]
    public void JsonAlone_IsNotReported()
        => Reported("""
            [GridAdapter<Customer>(Framework = GridFramework.DevExpress)]
            [GridExport(InterchangeFormat.Json)]
            public partial class CustomerGrid;
            """, "PRAG0760").Should().BeEmpty();

    [Fact]
    public void TwoExportedGridsOfOneEntity_AreReported()
    {
        var reported = Reported("""
            [GridAdapter<Customer>(Framework = GridFramework.DevExpress)]
            [GridExport(InterchangeFormat.Json)]
            public partial class CustomerGrid;

            [GridAdapter<Customer>(Framework = GridFramework.DevExpress)]
            [GridExport(InterchangeFormat.Json)]
            public partial class OtherCustomerGrid;
            """, "PRAG0761");

        reported.Should().NotBeEmpty();
        reported[0].GetMessage().Should().Contain("'CustomerGrid'").And.Contain("'OtherCustomerGrid'");
    }

    [Fact]
    public void AnImportKeyThatNamesNoMember_IsReported()
    {
        var reported = Reported("", "PRAG0762",
            onTheEntity: "[Importable<CreateCustomerMutation, CreateCustomerMutation>(Key = \"Code\", Formats = InterchangeFormat.Json)]");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'Code'");
        reported[0].Severity.Should().Be(DiagnosticSeverity.Error);
    }

    /// <summary>The control: a key the entity and the create mutation both have generates the import, and its permission.</summary>
    [Fact]
    public void AnImportKeyThatNamesAMember_IsGenerated_WithItsPermission()
    {
        var result = Run("", onTheEntity: "[Importable<CreateCustomerMutation, CreateCustomerMutation>(Key = nameof(Name), Formats = InterchangeFormat.Json)]");

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG07").Should().BeEmpty();
        var sources = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result);
        sources.Keys.Should().Contain(k => k.Contains("ImportCustomerAction"));
        sources.Values.Should().Contain(s => s.Contains("\"shop.customer.import\""));
    }

    [Fact]
    public void AJobThreshold_WithoutJobsAndStorage_IsReported()
    {
        var reported = Reported("", "PRAG0763", onTheEntity: "[Importable<CreateCustomerMutation>(Formats = InterchangeFormat.Json, JobAboveRows = 10)]");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("Pragmatic.Jobs and Pragmatic.Storage");
        reported[0].Severity.Should().Be(DiagnosticSeverity.Warning);
    }

    /// <summary>The control: without a threshold every import runs in the request, and nothing is missing.</summary>
    [Fact]
    public void NoJobThreshold_IsNotReported()
        => Reported("", "PRAG0763", onTheEntity: "[Importable<CreateCustomerMutation>(Formats = InterchangeFormat.Json)]").Should().BeEmpty();
}
