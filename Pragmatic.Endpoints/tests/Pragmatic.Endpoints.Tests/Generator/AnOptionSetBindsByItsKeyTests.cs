using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Endpoints.Tests.Generator;

/// <summary>
///     A query or route value of an enum marked <c>[OptionSet]</c> is bound by its key, through the generated
///     <c>{Enum}Options.TryFromKey</c>, as the body and the column carry it; <c>Enum.TryParse</c> would take the name and refuse
///     the key. A plain enum, the control, still binds by name.
/// </summary>
/// <remarks>
///     Asserted by shape, as <see cref="GetBindsFromQueryStringTests" /> explains: this project cannot compile a generated
///     endpoint. <c>OptionSetAttribute</c> is declared here as Pragmatic.Persistence declares it; the generator reads it by name.
/// </remarks>
public class AnOptionSetBindsByItsKeyTests : EndpointsGeneratorTestBase
{
    private const string Source = """
        using System;
        using Pragmatic.Endpoints;
        using Pragmatic.Endpoints.Attributes;
        using Pragmatic.Endpoints.Base;

        namespace Pragmatic.Persistence.OptionSets
        {
            [AttributeUsage(AttributeTargets.Enum)]
            public sealed class OptionSetAttribute : Attribute { }
        }

        namespace TestApp.Orders
        {
            [Pragmatic.Persistence.OptionSets.OptionSet]
            public enum OrderStatus { Draft, Sent }

            public enum Direction { Up, Down }

            public record Row(string Name);

            [Endpoint(HttpVerb.Get, "/orders")]
            public partial class ListOrdersEndpoint : Endpoint<Row[]>
            {
                public OrderStatus? Status { get; init; }
                public Direction? Sort { get; init; }
            }
        }
        """;

    [Fact]
    public void AnOptionSet_IsBoundByItsKey()
    {
        var handler = GetGeneratedSource(RunGenerator(Source), "Endpoint")!;

        handler.Should().Contain("global::TestApp.Orders.OrderStatusOptions.TryFromKey(");
        handler.Should().NotContain("TryBindEnum<global::TestApp.Orders.OrderStatus>");
    }

    [Fact]
    public void APlainEnum_IsStillBoundByName()
    {
        var handler = GetGeneratedSource(RunGenerator(Source), "Endpoint")!;

        handler.Should().Contain("TryBindEnum<global::TestApp.Orders.Direction>");
    }
}
