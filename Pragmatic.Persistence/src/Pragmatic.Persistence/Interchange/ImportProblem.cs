namespace Pragmatic.Persistence.Interchange;

/// <summary>Why a row was refused.</summary>
/// <param name="Column">The column the problem is in, or <c>null</c> when it is the row's as a whole (a rule, a permission).</param>
/// <param name="Code">A stable code: the error's own when the mutation refused the row, <c>import.unreadable</c> when a cell could not be read.</param>
/// <param name="Message">What a person reads.</param>
public sealed record ImportProblem(string? Column, string Code, string Message);
