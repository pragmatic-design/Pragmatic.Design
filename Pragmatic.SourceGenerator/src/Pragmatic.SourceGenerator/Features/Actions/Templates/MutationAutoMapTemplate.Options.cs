using System.Linq;
using Pragmatic.SourceGenerator.Features.Actions.Models;

namespace Pragmatic.SourceGenerator.Features.Actions.Templates;

/// <summary>The inactive options a write chooses: judged in <c>ApplyToEntity</c>, read back by the invoker through <c>RefusedOptions()</c>.</summary>
internal sealed partial class MutationAutoMapTemplate
{
    private const string ValidationError = "global::Pragmatic.Validation.Types.ValidationError";

    /// <summary>
    ///     Whether this mutation writes an <c>[OptionSet]</c> member of its entity, or a key to a <c>[Lookup]</c> with an Active member,
    ///     with validation there to report a refusal.
    /// </summary>
    private bool ChecksOptions => _model.ValidationIsAvailable
                                  && _model.MappedProperties.Any(p => p.OptionsClass is not null || p.LookupCheck is not null);

    /// <summary>
    ///     One check per option set the mutation writes: an inactive option is refused when the write would change the entity's value to it,
    ///     and kept when the entity already holds it. The entity is read before anything is written to it.
    /// </summary>
    private void RenderOptionChecks()
    {
        AppendLine("__refusedOptions = null;");
        foreach (var property in _model.MappedProperties.Where(p => p.OptionsClass is not null))
        {
            var value = property.IsNullable ? "__chosen" + property.MutationPropertyName : "this." + property.MutationPropertyName;
            var chosen = property.IsNullable ? $"this.{property.MutationPropertyName} is {{ }} {value} && " : "";
            AppendLine($"if ({chosen}!{property.OptionsClass}.IsActive({value}) && entity.{property.EntityPropertyName} != {value})");
            Block(() =>
            {
                AppendLine($"var __inactive = {ValidationError}.Valid.WithFor(nameof({property.MutationPropertyName}), \"validation.option.inactive\", "
                           + $"(\"key\", {property.OptionsClass}.ToKey({value})));");
                AppendLine("__refusedOptions = __refusedOptions is null ? __inactive : __refusedOptions.Value.Combine(__inactive);");
            });
        }

        foreach (var property in _model.MappedProperties.Where(p => p.LookupCheck is not null))
            RenderLookupCheck(property, property.LookupCheck!);
    }

    /// <summary>
    ///     A key to a <c>[Lookup]</c> row: refused when the write would change the entity's key to a row whose Active member is false,
    ///     and kept when the entity already holds it. The row is read from the lookup cache the navigation reads; a key the cache does
    ///     not hold is not judged here, since a row committed by another host may not have reached it yet: the database's constraint
    ///     answers for that one.
    /// </summary>
    private void RenderLookupCheck(MutationPropertyMapModel property, Persistence.OptionSets.Models.LookupActiveCheck check)
    {
        var name = property.MutationPropertyName;
        var chosen = "__chosen" + name;
        var row = "__row" + name;
        AppendLine($"if (this.{name} is {{ }} {chosen} && entity.{property.EntityPropertyName} != {chosen}");
        IncreaseIndent();
        AppendLine($"&& global::Pragmatic.Persistence.Entity.LookupResolver.TryGet<{check.LookupFullTypeName}, global::System.Guid>({chosen}, out var {row})");
        AppendLine($"&& !{row}!.{check.ActiveMember})");
        DecreaseIndent();
        Block(() =>
        {
            AppendLine($"var __inactive = {ValidationError}.Valid.WithFor(nameof({name}), \"validation.option.inactive\", "
                       + $"(\"key\", {chosen}.ToString()));");
            AppendLine("__refusedOptions = __refusedOptions is null ? __inactive : __refusedOptions.Value.Combine(__inactive);");
        });
    }

    /// <summary>
    ///     What <c>ApplyToEntity</c> refused here and in every nested write below: emitted on every mutation, as <c>ValidateNestedTree</c>
    ///     is, because a parent asks its children without knowing whether they write an option set.
    /// </summary>
    private void RenderRefusedOptions()
    {
        if (!_model.ValidationIsAvailable)
            return;

        AppendLine();
        if (ChecksOptions)
        {
            AppendLine($"private {ValidationError}? __refusedOptions;");
            AppendLine();
        }

        XmlSummary("The inactive options the last ApplyToEntity chose, here and in what this write nests.");
        AppendLine($"public {ValidationError}? RefusedOptions()");
        Block(() =>
        {
            AppendLine($"{ValidationError}? combined = {(ChecksOptions ? "__refusedOptions" : "null")};");
            foreach (var child in _model.Children.Where(c => c.IsChildMutation))
            {
                AppendLine($"if ({child.PropertyName} is not null)");
                Block(() =>
                {
                    if (child.IsCollection)
                    {
                        AppendLine($"foreach (var __element in {child.PropertyName})");
                        Block(() => Accumulate("__element.RefusedOptions()"));
                        return;
                    }

                    Accumulate($"{child.PropertyName}.RefusedOptions()");
                });
            }

            AppendLine("return combined;");
        });

        void Accumulate(string expression)
        {
            AppendLine($"if ({expression} is {{ IsFailure: true }} __refused)");
            IncreaseIndent();
            AppendLine("combined = combined is null ? __refused : combined.Value.Combine(__refused);");
            DecreaseIndent();
        }
    }
}
