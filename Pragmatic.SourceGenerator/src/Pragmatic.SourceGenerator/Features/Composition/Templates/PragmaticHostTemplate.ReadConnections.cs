// Pragmatic.SourceGenerator - Composition - The read connection of each database that declares one

using Pragmatic.SourceGenerator.Features.Composition.Models;

namespace Pragmatic.SourceGenerator.Features.Composition.Templates;

/// <summary>
///     Sends the reads of a database's EF Core contexts to the read connection <c>[PragmaticDatabase(ReadConfigKey = …)]</c> names (#1146).
/// </summary>
/// <remarks>
///     <para>
///         The key is known here, at compile time; its value is not, and a key declared with no value is the common state of a development
///         machine. So the call is written whenever the key is declared, and a key with no value routes nothing: the database then reads its
///         primary, as it did before the key existed.
///     </para>
///     <para>
///         ⚠️ The keys are passed, not <c>configuration[key]</c>. The values are read from the final configuration when the first context opens:
///         read here, they would be the ones known while the services are registered, before a test host or a later source has set its own.
///     </para>
/// </remarks>
internal sealed partial class PragmaticHostTemplate
{
    private void RenderReadConnection(HostIncludeModel database, string? provider, string? configKey, string dbSimpleName)
    {
        // An engine host (Sql, documents) wires its own sessions and their read connections: this is EF Core's.
        if (database.ReadConfigKey is not { Length: > 0 } readKey || provider == "InMemory" || string.IsNullOrEmpty(configKey)
            || !_model.DetectedFeatures.HasPersistenceEFCore)
            return;

        Comment($"Reads of {dbSimpleName} on its read connection ({readKey}); the primary when the key has no value");
        AppendLine($"global::Pragmatic.Persistence.EFCore.Connections.ReadConnectionServiceCollectionExtensions.AddReadConnection(services, \"{configKey}\", \"{readKey}\");");
    }
}
