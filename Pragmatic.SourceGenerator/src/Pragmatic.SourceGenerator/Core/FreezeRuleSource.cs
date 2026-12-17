namespace Pragmatic.SourceGenerator.Core;

/// <summary>
///     The statements that register an entity's freeze rules with <c>Pragmatic.Persistence.Freezing.FreezeRules</c>, for the
///     <c>[ModuleInitializer]</c> of the type they describe: the entity's own (<c>[Freezable]</c>), and one per freezable parent the entity is
///     frozen with (a <c>[PartOf]</c> aggregate, the parent of a trait's comment or note).
/// </summary>
/// <remarks>
///     A module initializer because every engine's save reads the rules, and the entity may live in a referenced module: they have to be there
///     before the first save, and no host call comes in between. The same reason as the grid fields'.
/// </remarks>
internal static class FreezeRuleSource
{
    private const string Freezing = "global::Pragmatic.Persistence.Freezing";

    /// <summary>The name of the generated method, on the entity or the trait's child.</summary>
    public const string MethodName = "RegisterFreezeRules";

    /// <summary>The freezable entity's own rule.</summary>
    /// <param name="entityFullType">The entity, with <c>global::</c>.</param>
    /// <param name="editableWhenFrozen">Its <c>[EditableWhenFrozen]</c> members.</param>
    /// <param name="writeFrozenPermission">The permission whose holder writes it while frozen.</param>
    public static string Own(string entityFullType, IEnumerable<string> editableWhenFrozen, string writeFrozenPermission)
    {
        var editable = string.Join(", ", editableWhenFrozen.Select(m => $"\"{m}\""));
        return $"{Freezing}.FreezeRules.Register(new {Freezing}.FreezeRule(typeof({entityFullType}), new string[] {{ {editable} }}, \"{writeFrozenPermission}\"));";
    }

    /// <summary>The rule of a child frozen with its parent.</summary>
    /// <param name="childFullType">The child, with <c>global::</c>.</param>
    /// <param name="parentFullType">The freezable parent, with <c>global::</c>.</param>
    /// <param name="foreignKey">The child's key to the parent's <c>PersistenceId</c>.</param>
    public static string Parent(string childFullType, string parentFullType, string foreignKey)
        => $"{Freezing}.FreezeRules.Register(new {Freezing}.FrozenParentRule(typeof({childFullType}), typeof({parentFullType}), static e => (({childFullType})e).{foreignKey}));";
}
