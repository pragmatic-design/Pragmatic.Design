namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>
///     One <c>[VisibleBy&lt;TDimension&gt;(property)]</c> of an entity: the rows whose <see cref="Property" /> is among the caller's ids of
///     the dimension, or empty, are the caller's.
/// </summary>
/// <param name="Dimension">The dimension, fully qualified with <c>global::</c>.</param>
/// <param name="Key">The dimension's key type (the <c>TKey</c> of its <c>IVisibilityDimension&lt;TKey&gt;</c>), fully qualified.</param>
/// <param name="Property">The entity's column holding the row's id.</param>
/// <param name="IsNullable">Whether the column is the nullable of the key: an empty value is everyone's.</param>
internal sealed record VisibleByModel(string Dimension, string Key, string Property, bool IsNullable)
{
    private const char Separator = '|';

    /// <summary>The dimension's full type name, without <c>global::</c>: how the engines' statements and the registered sources name it.</summary>
    public string DimensionName => Dimension.StartsWith("global::", System.StringComparison.Ordinal) ? Dimension.Substring(8) : Dimension;

    /// <summary>The EF Core named query filter the dimension is installed under; unique in the model, since a dimension is named once.</summary>
    public string FilterName => "VisibleBy:" + DimensionName;

    /// <summary>The form the persistence metadata carries it in, across assemblies.</summary>
    public string Encode() => string.Join(Separator.ToString(), Dimension, Key, Property, IsNullable ? "1" : "0");

    /// <summary>The model <see cref="Encode" /> wrote; null for a value it did not write.</summary>
    public static VisibleByModel? Decode(string value)
    {
        var parts = value.Split(Separator);
        return parts.Length == 4 ? new VisibleByModel(parts[0], parts[1], parts[2], parts[3] == "1") : null;
    }
}
