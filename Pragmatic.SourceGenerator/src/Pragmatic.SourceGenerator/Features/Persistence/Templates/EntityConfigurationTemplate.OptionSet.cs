using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

internal sealed partial class EntityConfigurationTemplate
{
    /// <summary>
    ///     <c>[OptionSet]</c> → the key, as text: a renamed or reordered member leaves the rows readable, which its number would not.
    ///     A converter of the enum itself: EF Core applies it to a nullable property too and never hands it a null.
    /// </summary>
    private static string OptionSetConversion(PropertyMetadataModel prop) => OptionSetConversion(prop.TypeName, prop.OptionSetClass!);

    private static string OptionSetConversion(string typeName, string options)
    {
        var enumType = "global::" + typeName.TrimEnd('?');
        return $".HasConversion(new global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<{enumType}, string>(" +
               $"value => {options}.ToKey(value), key => {options}.FromKey(key)))" +
               $".HasMaxLength({OptionSetTransform.KeyMaxLength})";
    }

    /// <summary>
    ///     A <c>[ValueObject]</c> holding an option set: the complex property configures that member with the same conversion, so the
    ///     key is what its column holds here too, as on the Sql and documents engines. The other members keep EF Core's convention.
    /// </summary>
    private void RenderValueObjectWithOptionSets(PropertyMetadataModel prop)
    {
        AppendLine($"builder.ComplexProperty(e => e.{prop.Name}, complex =>");
        AppendLine("{");
        IncreaseIndent();
        foreach (var column in prop.ValueObjectColumns)
            if (column is { OptionSetClass: { } options, MemberName: { } member })
                AppendLine($"complex.Property(v => v.{member}){OptionSetConversion(column.TypeName, options)};");
        DecreaseIndent();
        AppendLine("});");
    }
}
