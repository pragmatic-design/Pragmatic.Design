using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Models;

/// <summary>
///     A Pragmatic entity's change detection as a document (<c>IDocumentTracked&lt;T&gt;</c>): every field but the key and the version, a bit each
///     in declaration order.
/// </summary>
/// <param name="Hint">The generated file's hint name.</param>
/// <param name="Namespace">The entity's namespace; null in the global one.</param>
/// <param name="TypeName">The entity's simple name.</param>
/// <param name="FullName">The entity's fully qualified name.</param>
/// <param name="Fields">The tracked fields, in the order of their bits.</param>
/// <param name="HidesBase">A hierarchy's derived type: its registration hides the base entity's (#539).</param>
/// <param name="SoftDeleteRules">The relations of this entity, as the referrer, that declare <c>OnSoftDelete</c>, registered with the tracker.</param>
/// <param name="Freezable">A <c>[Freezable]</c> entity with a repository: its reader by key is registered with the tracker (<c>DocFreezeReaders</c>).</param>
internal sealed record DocumentTrackingModel(string Hint, string? Namespace, string TypeName, string FullName, EquatableArray<TrackedFieldModel> Fields, bool HidesBase = false,
    EquatableArray<DocSoftDeleteRuleModel> SoftDeleteRules = default, bool Freezable = false);
