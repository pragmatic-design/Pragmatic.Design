using System.Reflection;
using Pragmatic.Internationalization.Types;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>
///     <c>{Enum}Options.Label</c> answers a value's label in every language the compilation's translation files give it, with no provider:
///     a projection and a sort in SQL have none to ask. Executed from the compiled output.
/// </summary>
public class AnOptionSetLabelIsReadFromTheTranslationsTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => OptionSetCompilation.Compile(OptionSetCompilation.OrderStatus,
    [
        ("translations/en.json", """{ "order": { "status": { "draft": "Draft", "sent": "Sent" } } }"""),
        ("translations/it.json", """{ "order": { "status": { "draft": "Bozza", "sent": "Inviato" } } }"""),
    ]));

    [Fact]
    public void AValuesLabel_CarriesEachLanguageTheFilesGiveIt()
    {
        var draft = Label("Draft");

        draft["en"].Should().Be("Draft");
        draft["it"].Should().Be("Bozza");
        Label("Submitted")["it"].Should().Be("Inviato", "the label is looked up by the key [Option] gives, sent");
    }

    /// <summary>The control: a value no file translates reads as its key, not as an empty label a grid would sort first.</summary>
    [Fact]
    public void AValueNoFileTranslates_ReadsAsItsKey()
    {
        Label("OnHold")["it"].Should().Be("onHold");
    }

    private static LocalizedString Label(string name)
    {
        var assembly = Compiled.Value;
        var value = Enum.Parse(assembly.GetType("Shop.Orders.Enums.OrderStatus")!, name);
        var options = assembly.GetType("Shop.Orders.Enums.OrderStatusOptions") ?? throw new InvalidOperationException("no OrderStatusOptions");
        var label = options.GetMethod("Label", [value.GetType()]) ?? throw new InvalidOperationException("OrderStatusOptions has no Label(OrderStatus)");
        return (LocalizedString)label.Invoke(null, [value])!;
    }
}
