using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Models;

/// <summary>Pragmatic's read repository and repository for a Pragmatic entity on the documents engine, nested in its partial class.</summary>
/// <param name="Hint">The generated file's hint name.</param>
/// <param name="Namespace">The entity's namespace; null in the global one.</param>
/// <param name="EntityName">The entity's simple name.</param>
/// <param name="EntityType">The entity's fully qualified type.</param>
/// <param name="Queries">The declared queries <c>RunAsync(IQuery)</c> dispatches on.</param>
/// <param name="PagedQueries">The declared queries <c>RunAsync(IPagedQuery)</c> dispatches on.</param>
/// <param name="SoftDelete">A <c>[SoftDelete]</c> entity: its bulk delete marks the documents.</param>
/// <param name="Autocompletes">The entity's <c>[Autocomplete]</c> properties, a read each.</param>
/// <param name="HidesBase">A hierarchy's derived type: its repositories hide the base entity's (#539).</param>
/// <param name="UserMatch">A <c>[PragmaticUser]</c>: the read repository is its <c>IUserLookup&lt;TUser&gt;</c>, matching this member path (#594).</param>
/// <param name="PageKeys">
///     <c>PageAsync</c>'s keys (#946): the document's key, the fallback, then one per member a grid filter of the entity sorts by.
/// </param>
/// <param name="LogicKeyRead">
///     The specification that selects the document an <c>entity</c> carries the domain key of (<c>Transforms.LogicKeyRead</c>), which
///     <c>UpsertByLogicKeyAsync</c> reads by; null when the entity declares no <c>[LogicKey]</c>.
/// </param>
/// <param name="CustomFieldsField">
///     The values field of a <c>[HasCustomFields]</c> entity (#1149): <c>PageAsync</c> sorts by one of its keys, the field's id picked at runtime;
///     null for any other entity.
/// </param>
internal sealed record DocReadRepositoryModel(
    string Hint,
    string? Namespace,
    string EntityName,
    string EntityType,
    EquatableArray<DocRunCaseModel> Queries,
    EquatableArray<DocRunCaseModel> PagedQueries,
    bool SoftDelete,
    EquatableArray<string> Autocompletes,
    bool HidesBase = false,
    string? UserMatch = null,
    EquatableArray<Sql.Models.PageOrderKeyModel> PageKeys = default,
    string? LogicKeyRead = null,
    string? CustomFieldsField = null);
