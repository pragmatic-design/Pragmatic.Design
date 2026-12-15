namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

internal sealed partial class RepositoryTemplate
{
    /// <summary>
    ///     <c>IBulkRepository.UpsertByLogicKeyAsync</c>: the upsert by the entity's domain key that <see cref="RenderUpsertAsync" /> already
    ///     writes as provider SQL, reachable through the interface an operation may depend on (#1169). An entity without a <c>[LogicKey]</c>
    ///     has nothing to match on: PRAG0689 refuses the call at build, and a call it did not see throws here.
    /// </summary>
    private void RenderUpsertByLogicKeyAsync(string entityType)
    {
        XmlSummary($"Inserts the {_model.TypeName}, or updates the row whose domain key it carries, as one MERGE / ON CONFLICT on the key's columns.");
        XmlParam("entity", "The entity to write.");
        XmlParam("ct", "Cancellation token.");
        XmlReturns("The number of rows written.");

        AppendLine($"public global::System.Threading.Tasks.Task<int> UpsertByLogicKeyAsync({entityType} entity, global::System.Threading.CancellationToken ct = default)");
        if (_model.LogicKeys.Length > 0)
        {
            AppendLine("    => UpsertAsync(entity, global::Pragmatic.Persistence.EFCore.Bulk.UpsertMatch.LogicKey, ct);");
            return;
        }

        AppendLine($"    => throw new global::System.NotSupportedException({UpsertByLogicKeyMessages.NoLogicKey(_model.TypeName)});");
    }
}
