namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

/// <summary>
///     A member of an import's mutation that a cell fills: its name, the column it is read from (the name camel-cased, as a grid names its
///     columns, so an export reads back), the type a cell is read as, and how.
/// </summary>
/// <param name="Name">The mutation's member.</param>
/// <param name="Column">The column it is read from.</param>
/// <param name="ValueType">The type a cell is read as, without its nullability: <c>global::System.Int32</c>, an enum, <c>string</c>.</param>
/// <param name="Kind">How a cell is read: as text, by the type's <c>TryParse</c>, or as one of an enum's names.</param>
/// <param name="IsRequired">Whether the mutation declares the member <c>required</c>: a row without it is refused.</param>
/// <param name="IsNullable">Whether the member takes a null, which an empty cell gives it.</param>
internal sealed record ImportMemberModel(string Name, string Column, string ValueType, ImportValueKind Kind, bool IsRequired, bool IsNullable);
