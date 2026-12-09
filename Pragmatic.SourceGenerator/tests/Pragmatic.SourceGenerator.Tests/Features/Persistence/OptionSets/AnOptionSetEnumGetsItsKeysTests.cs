using Pragmatic.Internationalization.Providers;
using Pragmatic.Persistence.OptionSets;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>
///     An enum marked <c>[OptionSet]</c> gets <c>{Enum}Options</c>: a stable key per value (its name in camelCase, or the one
///     <c>[Option]</c> gives), the value a key names, the active flag, and the options with their labels from the translations.
///     Executed from the compiled output, not read from its text.
/// </summary>
public class AnOptionSetEnumGetsItsKeysTests
{
    private static Type Options => OptionSetCompilation.Type("Shop.Orders.Enums.OrderStatusOptions");

    [Fact]
    public void AValueIsStoredAsItsKey_NotItsNumber()
    {
        Invoke<string>("ToKey", Value("Draft")).Should().Be("draft");
        Invoke<string>("ToKey", Value("Submitted")).Should().Be("sent", "[Option] names the key");
        Invoke<string>("ToKey", Value("OnHold")).Should().Be("onHold");
    }

    [Fact]
    public void AKeyReadsBackItsValue_AndAnUnknownKeyIsNot()
    {
        var args = new object?[] { "sent", null };
        ((bool)Options.GetMethod("TryFromKey")!.Invoke(null, args)!).Should().BeTrue();
        args[1].Should().Be(Value("Submitted"));

        var unknown = new object?[] { "submitted", null };
        ((bool)Options.GetMethod("TryFromKey")!.Invoke(null, unknown)!).Should().BeFalse("the field name is not the key once [Option] renames it");
    }

    [Fact]
    public void AnInactiveValueIsNotActive()
    {
        Invoke<bool>("IsActive", Value("Draft")).Should().BeTrue();
        Invoke<bool>("IsActive", Value("OnHold")).Should().BeFalse();
    }

    [Fact]
    public void TheOptionsCarryTheirLabelInEachLanguage()
    {
        var provider = new InMemoryLocalizationProvider()
            .AddString("en", "order.status.draft", "Draft")
            .AddString("it", "order.status.draft", "Bozza");

        var options = (IReadOnlyList<Option>)Options.GetMethod("Describe")!.Invoke(null, [provider, (IReadOnlyList<string>)["en", "it"]])!;

        options.Select(o => o.Key).Should().Equal("draft", "sent", "onHold");
        options.Select(o => o.Active).Should().Equal(true, true, false);
        options[0].Label["en"].Should().Be("Draft");
        options[0].Label["it"].Should().Be("Bozza");
    }

    private static object Value(string name) => Enum.Parse(OptionSetCompilation.Type("Shop.Orders.Enums.OrderStatus"), name);

    private static T Invoke<T>(string method, object value) => (T)Options.GetMethod(method)!.Invoke(null, [value])!;
}
