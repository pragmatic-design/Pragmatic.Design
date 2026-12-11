using System.Linq;

namespace Pragmatic.SourceGenerator.Features.Actions.Templates;

/// <summary>
///     The keys a write chooses from a tenant's option list (<c>[TenantOptions]</c>): recorded in <c>ApplyToEntity</c>, where the value the
///     entity held is still there to compare with, and looked up by the invoker through <c>PendingOptionChecks()</c>, which can read the
///     database where the apply cannot.
/// </summary>
internal sealed partial class MutationAutoMapTemplate
{
    private const string TenantOptionCheck = "global::Pragmatic.Persistence.OptionSets.TenantOptionCheck";
    private const string PendingChecks = $"global::System.Collections.Generic.List<{TenantOptionCheck}>";

    /// <summary>Whether this mutation writes a <c>[TenantOptions]</c> member of its entity, with validation there to report a refusal.</summary>
    private bool ChecksTenantOptions => _model.ValidationIsAvailable && _model.MappedProperties.Any(p => p.TenantOptionCheck is not null);

    /// <summary>A lookup recorded per member the write would change: a row that keeps its key is not choosing it.</summary>
    private void RenderTenantOptionChecks()
    {
        AppendLine("__pendingOptionChecks = null;");
        foreach (var property in _model.MappedProperties.Where(p => p.TenantOptionCheck is not null))
        {
            var check = property.TenantOptionCheck!;
            var name = property.MutationPropertyName;
            var chosen = "__chosen" + name;
            AppendLine($"if (this.{name} is {{ }} {chosen} && entity.{property.EntityPropertyName} != {chosen})");
            IncreaseIndent();
            AppendLine($"(__pendingOptionChecks ??= new()).Add((services, ct) => global::{check.CheckFullTypeName}.CheckAsync(services, nameof({name}), "
                       + $"\"{check.Set}\", {chosen}, ct));");
            DecreaseIndent();
        }
    }

    /// <summary>
    ///     The lookups the last <c>ApplyToEntity</c> recorded here and in every nested write below: emitted on every mutation, as
    ///     <c>RefusedOptions()</c> is, because a parent asks its children without knowing whether they write such a member.
    /// </summary>
    private void RenderPendingOptionChecks()
    {
        if (!_model.ValidationIsAvailable)
            return;

        AppendLine();
        if (ChecksTenantOptions)
        {
            AppendLine($"private {PendingChecks}? __pendingOptionChecks;");
            AppendLine();
        }

        XmlSummary("The option keys the last ApplyToEntity chose from a tenant's lists, here and in what this write nests, still to be looked up.");
        AppendLine($"public global::System.Collections.Generic.IReadOnlyList<{TenantOptionCheck}>? PendingOptionChecks()");
        Block(() =>
        {
            var children = _model.Children.Where(c => c.IsChildMutation).ToList();
            if (children.Count == 0)
            {
                AppendLine($"return {(ChecksTenantOptions ? "__pendingOptionChecks" : "null")};");
                return;
            }

            AppendLine($"{PendingChecks}? combined = {(ChecksTenantOptions ? "__pendingOptionChecks is null ? null : new(__pendingOptionChecks)" : "null")};");
            foreach (var child in children)
            {
                AppendLine($"if ({child.PropertyName} is not null)");
                Block(() =>
                {
                    if (child.IsCollection)
                    {
                        AppendLine($"foreach (var __element in {child.PropertyName})");
                        Block(() => Accumulate("__element.PendingOptionChecks()"));
                        return;
                    }

                    Accumulate($"{child.PropertyName}.PendingOptionChecks()");
                });
            }

            AppendLine("return combined;");
        });

        void Accumulate(string expression)
        {
            AppendLine($"if ({expression} is {{ Count: > 0 }} __pending)");
            IncreaseIndent();
            AppendLine("(combined ??= new()).AddRange(__pending);");
            DecreaseIndent();
        }
    }
}
