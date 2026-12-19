using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Templates;

/// <summary>
///     A row written through a mutation: each member read from its cell by code written for its type, the problems gathered, then the mutation
///     invoked through its invoker, the door every caller uses. Under a dry run the boundary's unit of work is claimed around the invocation
///     and never saved, so the row is judged and nothing is written.
/// </summary>
internal sealed partial class ImportActionTemplate
{
    private void RenderCreate()
    {
        AppendLine($"private static readonly {import.Create.FullTypeName} s_createDefaults = new() {{ {Required(import.Create)} }};");
        AppendLine();
        AppendLine($"private static async global::System.Threading.Tasks.Task<{Interchange}.ImportRowResult> CreateAsync(global::System.Collections.Generic.IReadOnlyList<string?> row, int number, {Interchange}.ImportColumns columns, global::System.IServiceProvider services, bool dryRun, global::System.Threading.CancellationToken ct)");
        Block(() =>
        {
            RenderMembers(import.Create);
            RenderInvocation(import.Create, "s_createDefaults", preloaded: null, $"{Interchange}.ImportRowOutcome.Created");
        });
        AppendLine();
    }

    private void RenderUpdate()
    {
        var update = import.Update!;
        AppendLine($"private static readonly {update.FullTypeName} s_updateDefaults = new() {{ {Required(update)} }};");
        AppendLine();
        AppendLine($"private static async global::System.Threading.Tasks.Task<{Interchange}.ImportRowResult> UpdateAsync({Entity} existing, global::System.Collections.Generic.IReadOnlyList<string?> row, int number, {Interchange}.ImportColumns columns, global::System.IServiceProvider services, bool dryRun, global::System.Threading.CancellationToken ct)");
        Block(() =>
        {
            RenderMembers(update);
            RenderInvocation(update, "s_updateDefaults", preloaded: "existing", $"{Interchange}.ImportRowOutcome.Updated");
        });
        AppendLine();
    }

    /// <summary>The <c>required</c> members of a defaults instance, which only lends its other members' initial values.</summary>
    private static string Required(ImportMutationModel mutation)
        => string.Join(", ", mutation.Members.Where(m => m.IsRequired).Select(m => m.Name)
            .Concat(mutation.IdMember is { } id ? [id] : [])
            .Select(name => $"{name} = default!"));

    /// <summary>Each member as a local: null when its cell is empty or absent; a problem when its cell is not its type, or a required value is empty.</summary>
    private void RenderMembers(ImportMutationModel mutation)
    {
        AppendLine($"var problems = new global::System.Collections.Generic.List<{Interchange}.ImportProblem>();");
        foreach (var member in mutation.Members)
        {
            var local = Local(member);
            AppendLine($"var {local}Cell = {Interchange}.ImportTable.Cell(row, columns[\"{member.Column}\"]);");
            if (member.Kind == ImportValueKind.Text)
            {
                AppendLine($"var {local} = {Interchange}.ImportCell.Text({local}Cell);");
            }
            else
            {
                var read = member.Kind == ImportValueKind.Enum ? "TryEnum" : "TryRead";
                AppendLine($"{member.ValueType}? {local} = null;");
                AppendLine($"if (!{Interchange}.ImportCell.IsEmpty({local}Cell))");
                Block(() =>
                {
                    AppendLine($"if ({Interchange}.ImportCell.{read}<{member.ValueType}>({local}Cell, out var parsed))");
                    AppendLine($"    {local} = parsed;");
                    AppendLine("else");
                    AppendLine($"    problems.Add({Interchange}.ImportCell.Unreadable(\"{member.Column}\", {local}Cell, \"{Shown(member)}\"));");
                });
            }

            // A required text is filled with an empty one, so the mutation's own rules judge it as they judge one the API is sent; a required
            // number, date or enum has no value that says "none", and is refused here.
            if (member.IsRequired && member.Kind != ImportValueKind.Text)
            {
                AppendLine($"if ({local} is null && {Interchange}.ImportCell.IsEmpty({local}Cell))");
                AppendLine($"    problems.Add({Interchange}.ImportCell.Missing(\"{member.Column}\"));");
            }
        }

        AppendLine("if (problems.Count > 0)");
        AppendLine("    return Refused(number, problems.ToArray());");
        AppendLine();
    }

    private void RenderInvocation(ImportMutationModel mutation, string defaults, string? preloaded, string outcome)
    {
        AppendLine($"var mutation = new {mutation.FullTypeName}");
        AppendLine("{");
        if (preloaded is not null && mutation.IdMember is { } id)
            AppendLine($"    {id} = {preloaded}.{id},");
        foreach (var member in mutation.Members)
        {
            var local = Local(member);
            AppendLine(member.IsRequired
                ? $"    {member.Name} = {local}{(member.Kind == ImportValueKind.Text ? " ?? \"\"" : ".Value")},"
                : $"    {member.Name} = {local} ?? {defaults}.{member.Name},");
        }

        AppendLine("};");
        AppendLine($"var invoker = {Services}.GetRequiredService<global::Pragmatic.Actions.Invoker.IMutationInvoker<{mutation.FullTypeName}, {Entity}>>(services);");
        AppendLine("// A dry run claims the boundary's unit of work around the write and never saves it: the row is judged, and nothing is written.");
        AppendLine("using var claim = dryRun");
        AppendLine($"    ? global::Pragmatic.Actions.Commit.CommitScope.Claim(global::Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions.GetRequiredKeyedService<global::Pragmatic.Persistence.Repository.IUnitOfWork>(services, typeof(global::{entity.BoundaryTypeFullName})), global::Pragmatic.Actions.Commit.CommitMode.Once)");
        AppendLine("    : default;");
        AppendLine(preloaded is null
            ? "var result = await invoker.InvokeAsync(mutation, ct).ConfigureAwait(false);"
            : $"var result = await invoker.InvokeAsync(mutation, {preloaded}, ct).ConfigureAwait(false);");
        AppendLine("if (result.IsFailure)");
        AppendLine($"    return Refused(number, global::System.Linq.Enumerable.ToArray({Interchange}.ImportProblems.Of(result.Error!)));");
        AppendLine($"return new {Interchange}.ImportRowResult(number, {outcome}, dryRun ? null : result.Value.Id.ToString(), []);");
    }

    private static string Local(ImportMemberModel member) => "__" + member.Column;

    /// <summary>The type a problem names, as a reader writes it: <c>System.Int32</c>, not <c>global::System.Int32</c>.</summary>
    private static string Shown(ImportMemberModel member) => member.ValueType.Replace("global::", "");
}
