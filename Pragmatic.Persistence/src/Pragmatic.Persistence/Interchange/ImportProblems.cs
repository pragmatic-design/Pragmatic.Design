using Pragmatic.Result;
using Pragmatic.Validation.Types;

namespace Pragmatic.Persistence.Interchange;

/// <summary>Why a row was refused, read off the error its write returned: a validation's issues one by one, any other error as itself.</summary>
public static class ImportProblems
{
    /// <summary>The problems <paramref name="error" /> names.</summary>
    public static IReadOnlyList<ImportProblem> Of(IError error)
    {
        Ensure.Ensure.ThrowIfNull(error);
        if (error is ValidationError { IsFailure: true } validation)
            return validation.Issues.Select(i => new ImportProblem(i.WirePath ?? i.PropertyPath, i.MessageKey, i.MessageKey)).ToList();
        return [new ImportProblem(null, error.Code, string.IsNullOrEmpty(error.Title) ? error.Code : error.Title)];
    }
}
