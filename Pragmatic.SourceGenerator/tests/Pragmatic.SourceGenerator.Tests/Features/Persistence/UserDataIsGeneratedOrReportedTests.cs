using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>[EnableUserData]</c> and <c>[UserData("kind")]</c> (#1144) at build: a declaration that cannot apply is reported (PRAG0767), with its
///     control where the attribute sits on the boundary, and a payload type is registered under its kind.
/// </summary>
/// <remarks>
///     What the routes save, list and share is proved on the Showcase host, on all three engines (<c>UserDataTests</c>); these pin the decisions
///     taken at compile time.
/// </remarks>
public class UserDataIsGeneratedOrReportedTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.IEntity>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.UserData.EnableUserDataAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Actions.Mutation.Mutation<>)),
        GeneratorTestHelper.FromType<Pragmatic.Result.IError>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Result.Result<,>)),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
    ];

    private static string Source(string declarations) => $$"""
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.UserData;

        namespace Shop
        {
            {{declarations}}
        }
        """;

    private static SourceGenRunResult Run(string declarations)
        => GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source(declarations), References);

    [Fact]
    public void EnableUserData_OnAClassThatIsNotABoundary_IsReported()
    {
        var reported = GeneratorTestHelper.GetGeneratorDiagnostics(Run("""
            [EnableUserData]
            public partial class ShopSettings;
            """), "PRAG0767").ToArray();

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("ShopSettings");
    }

    /// <summary>The control: the same attribute on a boundary is silent.</summary>
    [Fact]
    public void EnableUserData_OnABoundary_IsSilent()
        => GeneratorTestHelper.GetGeneratorDiagnostics(Run("""
            [Boundary]
            [EnableUserData]
            public partial class ShopBoundary;
            """), "PRAG0767").Should().BeEmpty();

    [Fact]
    public void APayloadType_IsRegisteredUnderItsKind_WhenTheModuleLoads()
    {
        var sources = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(Run("""
            [UserData("saved-search")]
            public sealed class SavedSearch
            {
                public string Text { get; init; } = "";
            }
            """));

        var kinds = sources.Single(s => s.Key.Contains("UserData.Kinds")).Value;
        kinds.Should().Contain("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        kinds.Should().Contain("Register<global::Shop.SavedSearch>(\"saved-search\")");
    }
}
