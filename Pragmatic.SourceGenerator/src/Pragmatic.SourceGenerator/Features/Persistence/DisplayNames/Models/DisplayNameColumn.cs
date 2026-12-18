namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

/// <summary>
///     A table's or a column's name under both naming conventions: the reader sees the symbols and not the project's convention, the output step
///     sees the convention and no symbol. A name a <c>[Table]</c> or <c>[Column]</c> declares is the same in both.
/// </summary>
/// <param name="Plain">The name as the type or the member spells it.</param>
/// <param name="Snake">The name under <c>PragmaticNamingConvention=SnakeCase</c>.</param>
internal sealed record DisplayNameColumn(string Plain, string Snake)
{
    /// <summary>The name under the project's convention.</summary>
    public string For(bool snakeCase) => snakeCase ? Snake : Plain;
}
