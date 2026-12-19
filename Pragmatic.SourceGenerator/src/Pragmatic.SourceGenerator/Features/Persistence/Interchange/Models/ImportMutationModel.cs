using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

/// <summary>A mutation an import writes a row through: its type and the members a cell fills, in the order it declares them.</summary>
/// <param name="FullTypeName">The mutation, fully qualified.</param>
/// <param name="Members">The members a cell fills.</param>
/// <param name="IdMember">
///     For the update mutation, the member that addresses the record: the one it declares (<c>Id</c> or <c>PersistenceId</c>), or the <c>Id</c>
///     the generator adds to it. Filled from the record the key found, never from a cell. <c>null</c> for the create mutation.
/// </param>
internal sealed record ImportMutationModel(string FullTypeName, EquatableArray<ImportMemberModel> Members, string? IdMember = null);
