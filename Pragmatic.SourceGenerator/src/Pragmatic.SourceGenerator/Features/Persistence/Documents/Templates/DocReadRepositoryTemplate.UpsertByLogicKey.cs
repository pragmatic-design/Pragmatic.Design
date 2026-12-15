using Pragmatic.SourceGenerator.Features.Persistence.Templates;

namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Templates;

internal sealed partial class DocReadRepositoryTemplate
{
    /// <summary>
    ///     <c>IBulkRepository.UpsertByLogicKeyAsync</c> (#1169), as on the Sql engine: the document read by the domain key through the
    ///     specification the shape declares, with the caller's filters; the entity then takes its key and is written by the unit of work's
    ///     upsert, which replaces the document, or inserts it when none was read. An entity without a <c>[LogicKey]</c> has nothing to match
    ///     on: PRAG0689 refuses the call at build, and one it did not see throws.
    /// </summary>
    private void RenderUpsertByLogicKey(string type)
    {
        AppendLine($"        public async {Task}<int> UpsertByLogicKeyAsync({type} entity, {Token})");
        AppendLine("        {");
        if (model.LogicKeyRead is not { } read)
        {
            AppendLine($"            throw new global::System.NotSupportedException({UpsertByLogicKeyMessages.NoLogicKey(model.EntityName)});");
            AppendLine("        }");
            AppendLine();
            return;
        }

        AppendLine("            global::System.ArgumentNullException.ThrowIfNull(entity);");
        AppendLine($"            var existing = await _read.FirstOrDefaultAsync({read}, ct);");
        AppendLine("            if (existing is not null)");
        AppendLine("                entity.PersistenceId = existing.PersistenceId;");
        AppendLine($"            return await unitOfWork.UpsertManyAsync([entity], (_, _) => {Task}.FromResult(existing is not null), ct);");
        AppendLine("        }");
        AppendLine();
    }
}
