using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Pragmatic.Actions.Attributes;
using Pragmatic.Composition.Attributes;
using Pragmatic.Internationalization.Providers;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.OptionSets;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>
///     An <c>[OptionSet]</c> property is stored as its key: the generated EF Core configuration converts it through
///     <c>{Enum}Options</c>, in a text column of 64. A plain enum beside it keeps its number.
/// </summary>
public class AnOptionSetIsStoredByItsKeyTests
{
    private const string Source = """
        global using System;
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Persistence.OptionSets;

        namespace Shop.Orders
        {
            [Boundary]
            public partial class OrdersBoundary;

            [OptionSet]
            public enum OrderStatus { Draft = 0, [Option("sent")] Submitted = 1 }

            public enum Priority { Low, High }

            [ValueObject]
            public sealed record Route(OrderStatus Leg, Priority Urgency, string Stop);

            [Entity]
            public partial class Order : IEntity
            {
                public OrderStatus Status { get; set; }
                public OrderStatus? Previous { get; set; }
                public OrderStatus Settled { get; private set; }
                public Priority Level { get; set; }
                public Route Way { get; set; } = new(OrderStatus.Draft, Priority.Low, "");
                public Route? Detour { get; set; }
            }

            public static class Program { public static void Main() { } }
        }
        """;

    /// <summary>
    ///     Every assembly this suite runs with: the whole host is emitted, and what its generated code names (DI, JSON, specifications)
    ///     is the application's, not this feature's.
    /// </summary>
    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path)),
        .. new[] { typeof(OptionSetAttribute), typeof(BoundaryAttribute), typeof(ModuleAttribute), typeof(ILocalizationProvider),
                typeof(Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute), typeof(RelationalEntityTypeBuilderExtensions) }
            .Select(t => t.Assembly.Location).Distinct()
            .Where(location => !((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Contains(location, StringComparison.OrdinalIgnoreCase))
            .Select(location => (MetadataReference)MetadataReference.CreateFromFile(location)),
    ];

    private static readonly Lazy<(SourceGenRunResult Result, Assembly Assembly)> Host = new(Compile);

    [Fact]
    public void TheConfiguration_ConvertsAnOptionSetToItsKey()
    {
        var status = Property("Status");

        status.GetValueConverter()!.ConvertToProvider(Value("Submitted")).Should().Be("sent");
        status.GetValueConverter()!.ConvertFromProvider("sent").Should().Be(Value("Submitted"));
        status.GetMaxLength().Should().Be(64);
    }

    [Fact]
    public void TheConfiguration_ConvertsANullableOptionSetToo()
    {
        var previous = Property("Previous");

        previous.GetValueConverter()!.ConvertToProvider(Value("Draft")).Should().Be("draft");
        previous.GetMaxLength().Should().Be(64);
    }

    /// <summary>A private setter takes the configuration's other path, the one that also sets the field access mode.</summary>
    [Fact]
    public void TheConfiguration_ConvertsAnOptionSetWithAPrivateSetter()
    {
        var settled = Property("Settled");

        settled.GetValueConverter()!.ConvertToProvider(Value("Submitted")).Should().Be("sent");
        settled.GetMaxLength().Should().Be(64);
    }

    /// <summary>A key no member declares is a row written by something else: read, it says so instead of becoming a default.</summary>
    [Fact]
    public void AStoredKeyTheSetDoesNotDeclare_Throws()
    {
        var convert = () => Property("Status").GetValueConverter()!.ConvertFromProvider("archived");

        convert.Should().Throw<InvalidOperationException>().WithMessage("*'archived'*OrderStatus*");
    }

    /// <summary>The control: a plain enum is not converted, and keeps the number EF Core stores by default.</summary>
    [Fact]
    public void APlainEnum_IsNotConverted()
        => Property("Level").GetValueConverter().Should().BeNull();

    /// <summary>
    ///     Inside a <c>[ValueObject]</c>, required or optional, an option set is its key too, as the Sql and documents engines store it; the
    ///     plain enum beside it keeps EF Core's convention.
    /// </summary>
    [Theory]
    [InlineData("Way")]
    [InlineData("Detour")]
    public void AnOptionSetInsideAValueObject_IsStoredAsItsKeyToo(string valueObject)
    {
        var route = ComplexProperty(valueObject);

        var leg = route.ComplexType.FindProperty("Leg")!;
        leg.GetValueConverter()!.ConvertToProvider(Value("Submitted")).Should().Be("sent");
        leg.GetMaxLength().Should().Be(64);
        route.ComplexType.FindProperty("Urgency")!.GetValueConverter().Should().BeNull("the control: a plain enum keeps its number");
    }

    private static IComplexProperty ComplexProperty(string name)
        => EntityType().FindComplexProperty(name) ?? throw new InvalidOperationException($"The model has no complex Order.{name}.");

    /// <summary>The property in the model EF Core builds with the generated configuration, under a provider's conventions (no connection opened).</summary>
    private static IProperty Property(string name)
        => EntityType().FindProperty(name) ?? throw new InvalidOperationException($"The model has no Order.{name}.");

    private static IEntityType EntityType()
    {
        var assembly = Host.Value.Assembly;
        var order = assembly.GetType("Shop.Orders.Order", throwOnError: true)!;
        var configuration = assembly.GetTypes().Single(t =>
            t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>) && i.GetGenericArguments()[0] == order));

        using var context = new ProbeContext(builder => builder.ApplyConfiguration((dynamic)Activator.CreateInstance(configuration)!));
        return context.Model.FindEntityType(order)!;
    }

    private sealed class ProbeContext(Action<ModelBuilder> configure) : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql("Host=unused");

        protected override void OnModelCreating(ModelBuilder modelBuilder) => configure(modelBuilder);
    }

    private static object Value(string member)
        => Enum.Parse(Host.Value.Assembly.GetType("Shop.Orders.OrderStatus", throwOnError: true)!, member);

    private static (SourceGenRunResult, Assembly) Compile()
    {
        var result = GeneratorTestHelper.RunGeneratorAsHost<PragmaticSourceGenerator>(Source, References);
        using var image = new MemoryStream();
        var emitted = result.OutputCompilation.Emit(image);
        emitted.Success.Should().BeTrue(string.Join("; ", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return (result, Assembly.Load(image.ToArray()));
    }
}
