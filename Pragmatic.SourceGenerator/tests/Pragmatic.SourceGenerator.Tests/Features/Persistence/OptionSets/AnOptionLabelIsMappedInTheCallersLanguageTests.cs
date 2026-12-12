using System.Linq.Expressions;
using System.Reflection;
using Pragmatic.Internationalization.Context;
using Pragmatic.Mapping.Attributes;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>
///     A DTO property marked <c>[OptionLabel("Status")]</c> carries the label of the option the entity's <c>Status</c> holds, in the culture
///     of the caller: through <c>FromEntity</c> and through the projection a query runs. Executed from the compiled output.
/// </summary>
public class AnOptionLabelIsMappedInTheCallersLanguageTests
{
    private const string Source = """
        namespace Shop.Orders.Enums
        {
            [Pragmatic.Persistence.OptionSets.OptionSet]
            public enum OrderStatus
            {
                Draft = 0,
                [Pragmatic.Persistence.OptionSets.Option("sent")] Submitted = 1,
                [Pragmatic.Persistence.OptionSets.Option(Active = false)] OnHold = 2,
            }
        }

        namespace Shop.Orders.Entities
        {
            public class Order
            {
                public System.Guid Id { get; set; }
                public Shop.Orders.Enums.OrderStatus Status { get; set; }
                public Shop.Orders.Enums.OrderStatus? Previous { get; set; }
            }
        }

        namespace Shop.Orders.Dtos
        {
            [Pragmatic.Mapping.Attributes.MapFrom<Shop.Orders.Entities.Order>]
            [Pragmatic.Mapping.Attributes.GenerateProjection]
            public partial class OrderDto
            {
                public System.Guid Id { get; init; }
                public Shop.Orders.Enums.OrderStatus Status { get; init; }

                [Pragmatic.Persistence.OptionSets.OptionLabel("Status")]
                public string StatusLabel { get; init; } = "";

                [Pragmatic.Persistence.OptionSets.OptionLabel("Previous")]
                public string? PreviousLabel { get; init; }
            }
        }
        """;

    private static readonly Lazy<Assembly> Compiled = new(() => OptionSetCompilation.Compile(Source,
    [
        ("translations/en.json", """{ "order": { "status": { "draft": "Draft", "sent": "Sent" } } }"""),
        ("translations/it.json", """{ "order": { "status": { "draft": "Bozza", "sent": "Inviato" } } }"""),
    ], typeof(MapFromAttribute<>), typeof(Pragmatic.Ensure.Ensure)));

    [Theory]
    [InlineData("en", "Sent")]
    [InlineData("it", "Inviato")]
    public void FromEntity_CarriesTheLabelInTheCallersLanguage(string culture, string expected)
    {
        var dto = InCulture(culture, () => FromEntity(Order("Submitted", previous: null)));

        Read(dto, "StatusLabel").Should().Be(expected);
        Read(dto, "PreviousLabel").Should().BeNull("an empty member has no option, so no label");
    }

    [Theory]
    [InlineData("en", "Draft")]
    [InlineData("it", "Bozza")]
    public void TheProjection_CarriesTheLabelInTheCallersLanguage(string culture, string expected)
    {
        var dto = InCulture(culture, () => Project(Order("Submitted", previous: "Draft")));

        Read(dto, "PreviousLabel").Should().Be(expected);
    }

    private static object Order(string status, string? previous)
    {
        var type = Compiled.Value.GetType("Shop.Orders.Entities.Order")!;
        var statusType = Compiled.Value.GetType("Shop.Orders.Enums.OrderStatus")!;
        var order = Activator.CreateInstance(type)!;
        type.GetProperty("Status")!.SetValue(order, Enum.Parse(statusType, status));
        type.GetProperty("Previous")!.SetValue(order, previous is null ? null : Enum.Parse(statusType, previous));
        return order;
    }

    private static object FromEntity(object order)
        => Dto.GetMethod("FromEntity", [order.GetType()])!.Invoke(null, [order])!;

    private static object Project(object order)
    {
        var projection = (LambdaExpression)Dto.GetProperty("Projection")!.GetValue(null)!;
        return projection.Compile().DynamicInvoke(order)!;
    }

    private static Type Dto => Compiled.Value.GetType("Shop.Orders.Dtos.OrderDto") ?? throw new InvalidOperationException("no OrderDto");

    private static string? Read(object dto, string property) => (string?)dto.GetType().GetProperty(property)!.GetValue(dto);

    private static object InCulture(string culture, Func<object> read)
    {
        var before = I18NContext.Current;
        I18NContext.Current = I18NContext.ForCulture(culture);
        try
        {
            return read();
        }
        finally
        {
            I18NContext.Current = before;
        }
    }
}
