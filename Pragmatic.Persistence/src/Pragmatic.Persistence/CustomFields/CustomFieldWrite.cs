namespace Pragmatic.Persistence.CustomFields;

/// <summary>A row a save writes, as an engine describes it to <see cref="CustomFieldWriteJudge" />.</summary>
/// <param name="Entity">The row.</param>
/// <param name="Added">True for a new row; false for a changed one.</param>
/// <param name="Original">The values the row held when it was read; empty for a new row.</param>
public sealed record CustomFieldWrite(IHasCustomFields Entity, bool Added, CustomFieldValues Original);
