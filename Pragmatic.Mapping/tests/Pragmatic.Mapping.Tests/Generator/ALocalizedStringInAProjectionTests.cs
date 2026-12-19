using System.Linq;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Mapping.Tests.Generator;

/// <summary>
///     A <c>LocalizedString</c> read as a <c>string</c> is the reader's content language (#1141), in a query
///     as well as in memory.
/// </summary>
/// <remarks>
///     The projection carried the implicit conversion, and the column is stored through a converter
///     whose provider type is <c>string</c>: EF Core took the conversion for "the column as stored" and
///     returned the JSON of every translation. <c>.Content</c> is evaluated on the client, after the
///     converter, in the request's content language. In memory the implicit conversion reads the interface
///     language, which is what a translation the application ships wants, not stored content: the mapping
///     names <c>.Content</c> there too.
/// </remarks>
public class ALocalizedStringInAProjectionTests : MappingGeneratorTestBase
{
    private const string Source = """
        using Pragmatic.Mapping.Attributes;

        namespace Pragmatic.Internationalization.Types
        {
            public sealed class LocalizedString
            {
                public string Value => "";
                public string Content => "";
                public static implicit operator string(LocalizedString t) => t.Value;
            }
        }

        namespace Contoso
        {
            public class Kind
            {
                public Pragmatic.Internationalization.Types.LocalizedString Name { get; set; } = new();
                public Pragmatic.Internationalization.Types.LocalizedString? Note { get; set; }
            }

            [MapFrom<Kind>]
            [GenerateProjection]
            public partial class KindDto
            {
                public string Name { get; init; } = "";
                public string? Note { get; init; }
            }
        }
        """;

    [Fact]
    public void TheProjection_ReadsTheValueInTheContentLanguage()
    {
        var result = RunGenerator(Source);

        HasCompilationErrors(result).Should().BeFalse(
            string.Join(", ", GetCompilationErrors(result).Select(d => d.ToString())));
        var mapping = GetGeneratedSource(result, "KindDto.Mapping");
        mapping.Should().Contain("Name = entity.Name.Content,");
        mapping.Should().Contain("Note = (entity.Note == null ? null : entity.Note.Content)");
    }

    [Fact]
    public void TheInMemoryMapping_ReadsTheContentLanguageToo()
    {
        var result = RunGenerator(Source);

        HasCompilationErrors(result).Should().BeFalse(
            string.Join(", ", GetCompilationErrors(result).Select(d => d.ToString())));
        var mapping = GetGeneratedSource(result, "KindDto.Mapping");
        mapping.Should().Contain("Name = entity.Name.Content,");
        mapping.Should().Contain("Note = entity.Note?.Content");
    }
}
