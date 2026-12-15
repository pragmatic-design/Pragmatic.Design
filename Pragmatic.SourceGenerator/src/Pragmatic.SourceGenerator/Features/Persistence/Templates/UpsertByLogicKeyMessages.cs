namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

/// <summary>
///     What the three engines' repositories throw for <c>UpsertByLogicKeyAsync</c> on an entity without a <c>[LogicKey]</c>, as a C# string
///     literal: one sentence, so a reader of any engine's exception is pointed at the same diagnostic.
/// </summary>
internal static class UpsertByLogicKeyMessages
{
    /// <summary>The literal for <paramref name="entityName" />.</summary>
    public static string NoLogicKey(string entityName)
        => $"\"UpsertByLogicKeyAsync matches a row by its [LogicKey], and {entityName} declares none: there is nothing to match on (PRAG0689).\"";
}
