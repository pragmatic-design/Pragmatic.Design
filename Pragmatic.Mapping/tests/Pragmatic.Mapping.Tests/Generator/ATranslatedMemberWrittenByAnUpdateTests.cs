using System.Linq;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Mapping.Tests.Generator;

/// <summary>
///     A translated member an update writes goes through <c>LocalizedString.WriteOnto</c> (#1141): a single text the client sent sets the
///     content language's entry and keeps the stored others; an object of translations replaces them.
/// </summary>
/// <remarks>
///     Assigned whole, a text sent in Italian would erase the English and German descriptions it never mentioned. The decision is the value's,
///     at runtime (<c>WritesOneEntry</c>): the generator cannot know which shape the request carried.
/// </remarks>
public class ATranslatedMemberWrittenByAnUpdateTests : MappingGeneratorTestBase
{
    private const string Source = """
        using Pragmatic.Mapping.Attributes;

        namespace Pragmatic.Internationalization.Types
        {
            public sealed class LocalizedString
            {
                public static LocalizedString WriteOnto(LocalizedString? stored, LocalizedString incoming) => incoming;
            }
        }

        namespace Contoso
        {
            public class Kind
            {
                public Pragmatic.Internationalization.Types.LocalizedString Name { get; set; } = new();
                public Pragmatic.Internationalization.Types.LocalizedString? Note { get; set; }
                public string Code { get; set; } = "";
            }

            [MapTo<Kind>]
            public partial class UpdateKind
            {
                public Pragmatic.Internationalization.Types.LocalizedString? Name { get; init; }
                public Pragmatic.Internationalization.Types.LocalizedString? Note { get; init; }
                public string? Code { get; init; }
            }
        }
        """;

    [Fact]
    public void TheUpdate_MergesATranslatedMemberOntoTheStoredValue()
    {
        var result = RunGenerator(Source);

        HasCompilationErrors(result).Should().BeFalse(
            string.Join(", ", GetCompilationErrors(result).Select(d => d.ToString())));
        var mapping = GetGeneratedSource(result, "UpdateKind.Mapping");
        mapping.Should().Contain("entity.Name = global::Pragmatic.Internationalization.Types.LocalizedString.WriteOnto(entity.Name, this.Name");
        mapping.Should().Contain("entity.Note = global::Pragmatic.Internationalization.Types.LocalizedString.WriteOnto(entity.Note, this.Note");
    }

    /// <summary>The control: a member that is not translated is assigned as before.</summary>
    [Fact]
    public void AnUntranslatedMember_IsAssigned()
    {
        var result = RunGenerator(Source);

        var mapping = GetGeneratedSource(result, "UpdateKind.Mapping");
        mapping.Should().NotContain("WriteOnto(entity.Code");
        mapping.Should().Contain("entity.Code = ");
    }
}
