using Pragmatic.Persistence.DisplayNames;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.DisplayNames;

/// <summary><see cref="DisplayNamePatterns" />: the text a tenant writes for a name, and the parts the database composes it from.</summary>
public sealed class DisplayNamePatternsTests
{
    [Fact]
    public void APattern_SplitsIntoTokensAndText_InOrder()
    {
        DisplayNamePatterns.TryParse("@Code - @Customer.Name (@Year).", out var parts, out var problem).Should().BeTrue();

        problem.Should().BeNull();
        parts.Should().BeEquivalentTo(new[]
        {
            new DisplayNamePart(true, "Code"), new DisplayNamePart(false, " - "), new DisplayNamePart(true, "Customer.Name"),
            new DisplayNamePart(false, " ("), new DisplayNamePart(true, "Year"), new DisplayNamePart(false, ")."),
        });
        DisplayNamePatterns.ToJson(parts).Should().Be("""[{"t":"Code"},{"l":" \u002d "},{"t":"Customer.Name"},{"l":" ("},{"t":"Year"},{"l":")."}]""");
    }

    [Fact]
    public void ABracedToken_TakesAnyCharacter_AndADoubleAt_IsTheCharacter()
    {
        DisplayNamePatterns.TryParse("@{CustomFields.my-field}@@x", out var parts, out _).Should().BeTrue();

        parts.Should().BeEquivalentTo(new[] { new DisplayNamePart(true, "CustomFields.my-field"), new DisplayNamePart(false, "@x") });
    }

    [Theory]
    [InlineData("", "at least one part")]
    [InlineData("a @ b", "starts no token")]
    [InlineData("@{Code", "never closes")]
    [InlineData("@{}", "is empty")]
    public void NotAPattern_IsRefused_WithItsReason(string text, string reason)
    {
        DisplayNamePatterns.TryParse(text, out _, out var problem).Should().BeFalse();

        problem.Should().Contain(reason);
    }

    [Fact]
    public void AnUnknownToken_IsNamed_OnceEach()
    {
        DisplayNamePatterns.TryParse("@Code @Nope @Code @Customer.Region.Name @Nope", out var parts, out _).Should().BeTrue();

        DisplayNamePatterns.UnknownTokens(parts, ["Code", "Customer.Name"]).Should().BeEquivalentTo(["Nope", "Customer.Region.Name"]);
    }

    [Fact]
    public void TheJson_EscapesQuotesAndControls()
    {
        DisplayNamePatterns.ToJson([new DisplayNamePart(false, "a\"b\\c\n\u0001")]).Should().Be("""[{"l":"a\"b\\c\n\u0001"}]""");
    }

    [Fact]
    public void TheJson_SpellsNoParameterMarkerHyphenOrBrace()
    {
        // The JSON is a literal inside SQL text: an '@p1' would read as a parameter where a provider rewrites them, a brace as a placeholder of
        // EF Core's raw SQL, and a hyphen could spell the culture marker the statements carry.
        var json = DisplayNamePatterns.ToJson([new DisplayNamePart(false, "@p1 {0} x-pragmatic-culture")]);

        json.Should().Be("""[{"l":"\u0040p1 \u007b0\u007d x\u002dpragmatic\u002dculture"}]""");
    }
}
