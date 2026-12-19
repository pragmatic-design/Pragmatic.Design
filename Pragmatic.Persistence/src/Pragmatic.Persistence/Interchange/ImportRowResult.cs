namespace Pragmatic.Persistence.Interchange;

/// <summary>One row of an import's report.</summary>
/// <param name="Row">The row's number in the file, the first data row being 1.</param>
/// <param name="Outcome">What was, or in a dry run would be, done with it.</param>
/// <param name="Id">The record created or changed; <c>null</c> when refused, and in a dry run for a row that would be created.</param>
/// <param name="Problems">Why it was refused; empty otherwise.</param>
public sealed record ImportRowResult(int Row, ImportRowOutcome Outcome, string? Id, IReadOnlyList<ImportProblem> Problems);
