using System.Text.Json;
using Pragmatic.Identity;
using Pragmatic.Persistence.Repository;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     The custom fields' decision on a save, the same for every engine: each engine describes its rows (<see cref="CustomFieldWrite" />) and
///     reads definitions and option sets its own way, and this refuses or lets through.
/// </summary>
/// <remarks>
///     <para>
///         <b>Every key a row holds needs a definition</b> of the row's tenant and entity type, and its value must be of the definition's kind
///         (<see cref="CustomFieldKinds" />). A choice must name an option of the definition's own list, or of the option set it names, that is
///         still active.
///     </para>
///     <para>
///         <b>Only what changes is judged.</b> A value the save leaves as it was is not checked again: an option deactivated after a row chose
///         it stays on that row, as <c>[TenantOptions]</c> keeps it. A field becoming required does not refuse every later save of a row
///         without it: required fields are checked on a new row, and on a row whose values the save changes.
///     </para>
///     <para>
///         <b>A field with a write permission</b> refuses a caller without it when the save adds, changes or removes its value; a new row
///         carrying no value for it is not refused.
///     </para>
///     <para>A refusal is <see cref="CustomFieldError" />, thrown in a <see cref="PersistenceRuleViolationException" /> before anything is written.</para>
/// </remarks>
/// <param name="currentUser">Whose write it is.</param>
/// <param name="definitionsOf">The definitions of the caller's tenant for an entity type, read by the engine under the caller's filters.</param>
/// <param name="optionOf">
///     Whether the caller's tenant holds <c>key</c> in the option set <c>set</c> of the entity type's boundary: true when active, false when
///     inactive, null when it does not hold it.
/// </param>
public sealed class CustomFieldWriteJudge(
    ICurrentUser? currentUser,
    Func<Type, CancellationToken, ValueTask<IReadOnlyList<CustomFieldDefinition>>> definitionsOf,
    Func<Type, string, string, CancellationToken, ValueTask<bool?>> optionOf)
{
    /// <summary>Judges the save's rows and throws the first refusal.</summary>
    public async ValueTask JudgeAsync(IEnumerable<CustomFieldWrite> writes, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(writes);
        Dictionary<Type, Dictionary<string, CustomFieldDefinition>>? byType = null;
        foreach (var write in writes)
        {
            var current = write.Entity.CustomFields ?? new CustomFieldValues();
            var original = write.Added ? new CustomFieldValues() : write.Original;
            if (!write.Added && current.Equals(original))
                continue;

            var type = write.Entity.GetType();
            byType ??= [];
            if (!byType.TryGetValue(type, out var definitions))
            {
                definitions = new Dictionary<string, CustomFieldDefinition>(StringComparer.Ordinal);
                foreach (var definition in await definitionsOf(type, ct).ConfigureAwait(false))
                    definitions[definition.FieldId] = definition;
                byType[type] = definitions;
            }

            foreach (var (fieldId, value) in current)
            {
                if (original.TryGetValue(fieldId, out var before) && JsonElement.DeepEquals(before, value))
                    continue;
                if (!definitions.TryGetValue(fieldId, out var definition))
                    Refuse(type, fieldId, CustomFieldRefusal.UnknownField);
                else
                    await JudgeChangeAsync(type, definition, value, ct).ConfigureAwait(false);
            }

            foreach (var (fieldId, _) in original)
            {
                if (!current.ContainsKey(fieldId) && definitions.TryGetValue(fieldId, out var definition))
                    EnsureWritable(type, definition);
            }

            foreach (var definition in definitions.Values)
            {
                if (definition.Required && !current.ContainsKey(definition.FieldId))
                    Refuse(type, definition.FieldId, CustomFieldRefusal.Required);
            }
        }
    }

    private async ValueTask JudgeChangeAsync(Type type, CustomFieldDefinition definition, JsonElement value, CancellationToken ct)
    {
        EnsureWritable(type, definition);
        if (!CustomFieldKinds.Accepts(definition.Kind, value))
            Refuse(type, definition.FieldId, CustomFieldRefusal.WrongKind);
        if (definition.Kind != CustomFieldKind.Choice)
            return;

        var key = value.GetString()!;
        bool? active = null;
        if (definition.Options.Count > 0)
        {
            foreach (var option in definition.Options)
            {
                if (string.Equals(option.Key, key, StringComparison.Ordinal))
                    active = option.Active;
            }
        }
        else if (!string.IsNullOrEmpty(definition.OptionSet))
        {
            active = await optionOf(type, definition.OptionSet, key, ct).ConfigureAwait(false);
        }

        if (active is null)
            Refuse(type, definition.FieldId, CustomFieldRefusal.UnknownOption);
        if (active == false)
            Refuse(type, definition.FieldId, CustomFieldRefusal.InactiveOption);
    }

    private void EnsureWritable(Type type, CustomFieldDefinition definition)
    {
        if (!string.IsNullOrEmpty(definition.WritePermission) && currentUser?.Authorization.HasPermission(definition.WritePermission) != true)
            Refuse(type, definition.FieldId, CustomFieldRefusal.NotWritable);
    }

    private static void Refuse(Type type, string fieldId, CustomFieldRefusal reason)
        => throw new PersistenceRuleViolationException(new CustomFieldError { EntityType = type.Name, FieldId = fieldId, Reason = reason });
}
