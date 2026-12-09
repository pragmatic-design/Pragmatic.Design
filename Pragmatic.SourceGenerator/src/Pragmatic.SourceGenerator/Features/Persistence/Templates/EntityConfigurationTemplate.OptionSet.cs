using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

internal sealed partial class EntityConfigurationTemplate
{
    /// <summary>
    ///     <c>[OptionSet]</c> → the key, as text: a renamed or reordered member leaves the rows readable, which its number would not.
    ///     A converter of the enum itself: EF Core applies it to a nullable property too and never hands it a null.
    /// </summary>
    private static string OptionSetConversion(PropertyMetadataModel prop)
    {
        var options = prop.OptionSetClass;
        var enumType = "global::" + prop.TypeName.TrimEnd('?');
        return $".HasConversion(new global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<{enumType}, string>(" +
               $"value => {options}.ToKey(value), key => {options}.FromKey(key)))" +
               $".HasMaxLength({OptionSetTransform.KeyMaxLength})";
    }
}
