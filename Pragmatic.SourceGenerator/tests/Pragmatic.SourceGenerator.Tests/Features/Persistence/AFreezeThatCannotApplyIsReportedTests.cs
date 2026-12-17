using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>[Freezable]</c> reports at build what would otherwise read as a promise: an <c>[EditableWhenFrozen]</c> member of a type that is
///     never frozen (PRAG0691), and a <c>[Resource]</c> asking for the freeze routes on an entity that has no freeze (PRAG2610). Each with its
///     control, where the same source with the cause taken away is silent.
/// </summary>
/// <remarks>
///     What a freeze refuses is proved on the Showcase host, on all three engines (<c>AFrozenRecordRefusesEveryWriteTests</c>,
///     <c>AFrozenGuestTests</c>); these pin the decisions taken at compile time, which no request can reach.
/// </remarks>
public class AFreezeThatCannotApplyIsReportedTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.IEntity>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.ResourceAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Actions.Mutation.Mutation<>)),
        GeneratorTestHelper.FromType<Pragmatic.Result.IError>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Result.Result<,>)),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
    ];

    private static string Source(string entity) => $$"""
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Entity;

        namespace Shop
        {
            [Boundary]
            public partial class ShopBoundary;
        }

        namespace Shop.Entities
        {
            {{entity}}
        }
        """;

    private static Diagnostic[] Reported(string entity, string id)
        => GeneratorTestHelper.GetGeneratorDiagnostics(GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source(entity), References), id)
            .ToArray();

    [Fact]
    public void EditableWhenFrozen_OnAnEntityThatIsNotFreezable_IsReported()
    {
        var reported = Reported("""
            [Entity]
            public partial class Contract : IEntity
            {
                [EditableWhenFrozen]
                public string? Note { get; set; }
            }
            """, "PRAG0691");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'Note'");
        reported[0].GetMessage().Should().Contain("'Contract'");
        reported[0].Severity.Should().Be(DiagnosticSeverity.Warning);
    }

    /// <summary>The control: the same member on a freezable entity is the exception it means to be.</summary>
    [Fact]
    public void EditableWhenFrozen_OnAFreezableEntity_IsNotReported()
        => Reported("""
            [Entity]
            [Freezable]
            public partial class Contract : IEntity
            {
                [EditableWhenFrozen]
                public string? Note { get; set; }
            }
            """, "PRAG0691").Should().BeEmpty();

    [Fact]
    public void TheFreezeCapability_OnAnEntityThatIsNotFreezable_IsReported()
    {
        var reported = Reported("""
            [Entity]
            [Resource("contracts", Capabilities = ResourceCapabilities.Read | ResourceCapabilities.Freeze)]
            public partial class Contract : IEntity
            {
                public string Title { get; set; } = "";
            }
            """, "PRAG2610");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("ResourceCapabilities.Freeze");
        reported[0].GetMessage().Should().Contain("not [Freezable]");
    }

    /// <summary>The control: on a freezable entity the capability applies, and nothing is reported.</summary>
    [Fact]
    public void TheFreezeCapability_OnAFreezableEntity_IsNotReported()
        => Reported("""
            [Entity]
            [Freezable]
            [Resource("contracts", Capabilities = ResourceCapabilities.Read | ResourceCapabilities.Freeze)]
            public partial class Contract : IEntity
            {
                public string Title { get; set; } = "";
            }
            """, "PRAG2610").Should().BeEmpty();

    /// <summary><c>All</c> means everything that applies: on an entity with no freeze it asks for none, and says nothing.</summary>
    [Fact]
    public void All_OnAnEntityThatIsNotFreezable_IsNotReported()
        => Reported("""
            [Entity]
            [Resource("contracts", Capabilities = ResourceCapabilities.All)]
            public partial class Contract : IEntity
            {
                public string Title { get; set; } = "";
            }
            """, "PRAG2610").Should().BeEmpty();
}
