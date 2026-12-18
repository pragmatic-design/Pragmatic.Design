namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;

internal sealed partial class DisplayNameStatementsTemplate
{
    private void RenderEnsureTriggers()
    {
        XmlSummary(
            "Installs the triggers that write a name again when a table a token reads changes, dropping the previous ones first: run with the " +
            "migrations, in the host's default culture. Nothing on a database the boundary's engine cannot name.");
        AppendLine($"public static async {Task} EnsureTriggersAsync(global::System.IServiceProvider services, {Token} ct = default)");
        Block(() =>
        {
            AppendLine("var database = Database(services);");
            AppendLine("if (database.Dialect is not { } dialect)");
            IncreaseIndent();
            AppendLine("return;");
            DecreaseIndent();
            AppendLine($"var culture = {Ns}.DisplayNameCulture.Of(services);");
            AppendLine("foreach (var type in Types)");
            Block(() =>
            {
                AppendLine($"var statements = {Ns}.DisplayNameRegistry.Of(type)!.In(dialect, culture);");
                AppendLine("foreach (var drop in statements.DropTriggers)");
                IncreaseIndent();
                AppendLine("await database.ExecuteAsync(drop, [], ct).ConfigureAwait(false);");
                DecreaseIndent();
                AppendLine("foreach (var trigger in statements.Triggers)");
                IncreaseIndent();
                AppendLine("await database.ExecuteAsync(trigger, [], ct).ConfigureAwait(false);");
                DecreaseIndent();
            });
        });
    }

    private void RenderRecompute()
    {
        XmlSummary(
            "Writes every name of the boundary again from the patterns that apply now, in batches of the key's order: each batch's last key is read " +
            "first, then one UPDATE composes the batch's names in the database. The rows written.");
        AppendLine($"public static async global::System.Threading.Tasks.Task<int> RecomputeAsync(global::System.IServiceProvider services, {Token} ct = default)");
        Block(() =>
        {
            AppendLine("var database = Database(services);");
            AppendLine("if (database.Dialect is not { } dialect)");
            IncreaseIndent();
            AppendLine("return 0;");
            DecreaseIndent();
            AppendLine($"var culture = {Ns}.DisplayNameCulture.Of(services);");
            AppendLine("var written = 0;");
            AppendLine("foreach (var type in Types)");
            Block(() =>
            {
                AppendLine($"var statements = {Ns}.DisplayNameRegistry.Of(type)!.In(dialect, culture);");
                AppendLine("var end = await database.KeyAsync(statements.FirstBatchEnd, [], ct).ConfigureAwait(false);");
                AppendLine("if (end is null)");
                IncreaseIndent();
                AppendLine("continue;");
                DecreaseIndent();
                AppendLine("written += await database.ExecuteAsync(statements.FirstBatch, [], ct).ConfigureAwait(false);");
                AppendLine("while (await database.KeyAsync(statements.NextBatchEnd, [end], ct).ConfigureAwait(false) is { } next)");
                Block(() =>
                {
                    AppendLine("written += await database.ExecuteAsync(statements.NextBatch, [end], ct).ConfigureAwait(false);");
                    AppendLine("end = next;");
                });
            });
            AppendLine("return written;");
        });
    }

    private void RenderDatabase()
    {
        var get = Table.BoundaryFullTypeName is { } keyed
            ? $"global::Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions.GetRequiredKeyedService<{Ns}.IDisplayNameDatabase>(services, typeof(global::{keyed}))"
            : $"global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<{Ns}.IDisplayNameDatabase>(services)";
        // Keyed by the boundary, as every engine registers its session and its unit of work.
        AppendLine($"private static {Ns}.IDisplayNameDatabase Database(global::System.IServiceProvider services) => {get};");
    }
}
