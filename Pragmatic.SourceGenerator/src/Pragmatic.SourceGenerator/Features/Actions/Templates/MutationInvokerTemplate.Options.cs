using System.Linq;

namespace Pragmatic.SourceGenerator.Features.Actions.Templates;

/// <summary>The invoker's side of the option checks: it reads what the mutation's <c>ApplyToEntity</c> refused.</summary>
internal sealed partial class MutationInvokerTemplate
{
    /// <summary>
    ///     The override that reads <c>RefusedOptions()</c>, where this mutation or a child mutation it nests writes an option set: the
    ///     same condition under which the mutation's template writes the method (<c>MutationAutoMapTemplate</c>).
    /// </summary>
    private void RenderRefusedOptions()
    {
        if (!_model.ValidationIsAvailable)
            return;
        if (!_model.MappedProperties.Any(p => p.OptionsClass is not null || p.LookupCheck is not null) && !_model.Children.Any(c => c.IsChildMutation))
            return;

        AppendLine();
        AppendLine("protected override global::Pragmatic.Validation.Types.ValidationError? RefusedOptions("
                   + $"{_model.FullTypeName} mutation) => mutation.RefusedOptions();");
    }
}
