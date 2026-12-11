using System.IO;
using System.Linq;
using Pragmatic.Testing.Assertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Pragmatic.Testing.SourceGenerator.Tests;

/// <summary>
///     A member written to an entity property carrying <c>[TenantOptions]</c> takes a key the tenant has
///     listed. A synthesised string is a key nobody listed, and the create answers 422 — the contract would
///     report a broken endpoint where the application refused, correctly, a value it was never offered.
/// </summary>
/// <remarks>
///     Like a foreign key, such a value refers to a row that must exist, so it is not invented: an optional
///     member is left out of the body, a required one makes the body something the application supplies.
/// </remarks>
public class ATenantOptionIsNotInventedTests
{
    private const string Source = """
        namespace Pragmatic.Endpoints.Attributes
        {
            public enum HttpVerb { Get, Post, Put, Patch, Delete }
            public sealed class EndpointAttribute : System.Attribute
            {
                public EndpointAttribute(HttpVerb method, string route) { }
            }
            public sealed class EndpointGroupAttribute : System.Attribute
            {
                public EndpointGroupAttribute(string routePrefix) { }
            }
            public sealed class EndpointGroupAttribute<TGroup> : System.Attribute where TGroup : class { }
        }
        namespace Pragmatic.Authorization
        {
            public sealed class RequirePermissionAttribute : System.Attribute
            {
                public RequirePermissionAttribute(string permission) { }
            }
        }
        namespace Pragmatic.Actions.Mutation
        {
            public abstract class Mutation<TEntity> { }
        }
        namespace Pragmatic.Persistence.OptionSets
        {
            public sealed class TenantOptionsAttribute : System.Attribute
            {
                public TenantOptionsAttribute(string set) { }
            }
        }
        namespace App.Billing.Entities
        {
            public class Invoice
            {
                public string Number { get; set; }

                [Pragmatic.Persistence.OptionSets.TenantOptions("segment")]
                public string? Segment { get; set; }
            }
        }
        namespace App.Billing.Endpoints
        {
            [Pragmatic.Endpoints.Attributes.EndpointGroup("/api/invoices")]
            public sealed class InvoicesGroup { }

            [Pragmatic.Endpoints.Attributes.Endpoint(Pragmatic.Endpoints.Attributes.HttpVerb.Post, "")]
            [Pragmatic.Endpoints.Attributes.EndpointGroup<InvoicesGroup>]
            [Pragmatic.Authorization.RequirePermission("billing.invoice.create")]
            public class CreateInvoiceEndpoint : Pragmatic.Actions.Mutation.Mutation<App.Billing.Entities.Invoice>
            {
                public string Number { get; set; }
                public string? Segment { get; set; }
            }
        }
        """;

    [Fact]
    public void AnOptionalTenantOption_IsLeftOutOfTheBody_AndTheRestIsStillSent()
    {
        var source = Generate("Billing.Crud");

        source.Should().Contain("CreateInvoice_WithValidBody_IsCreated");
        source.Should().Contain("Number = \"test-\" + global::System.Guid.NewGuid(),");
        source.Should().NotContain("Segment =");
    }

    private static string Generate(string fileNamePart)
    {
        var tree = CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.Latest));
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var references = new[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Runtime.dll")),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "netstandard.dll"))
        };
        var compilation = CSharpCompilation.Create("ContractGenTest", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ContractTestGenerator());
        driver = driver.RunGenerators(compilation);

        return driver.GetRunResult().GeneratedTrees
            .FirstOrDefault(t => t.FilePath.Contains(fileNamePart))?.GetText().ToString() ?? "";
    }
}
