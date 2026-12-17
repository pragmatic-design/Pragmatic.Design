using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Logging.Templates;
using Pragmatic.SourceGenerator.Features.Logging.Transforms;
using Pragmatic.SourceGenerator.Features.RecycleBin.Models;

namespace Pragmatic.SourceGenerator.Features.RecycleBin.Templates;

/// <summary>
///     Generates <c>Purge{Boundary}RecycleBinJob</c>, the <c>[RecurringJob]</c> that deletes for good the rows of the boundary's bin
///     deleted longer ago than the retention.
/// </summary>
/// <remarks>
///     <para>
///         Raw, for the reads and the saves: a job has no user and no tenant, and the soft delete hides exactly the rows it is for. The
///         removal runs under <c>SoftDeleteScope.Suspend</c>, or the repository would mark the rows deleted a second time instead of
///         deleting them.
///     </para>
///     <para>
///         A row something of the boundary still points at is kept: deleting it would fail on the foreign key, or with a cascade take the
///         live row along. Children go before parents and each type is saved on its own, so a parent and the children deleted with it go
///         in the same run.
///     </para>
/// </remarks>
internal sealed class RecycleBinPurgeJobTemplate(RecycleBinModel model) : LogCallSiteTemplateBase
{
    private const string ToggleType = "global::Pragmatic.Persistence.Query.Filters.IQueryFilterToggle";
    private const string UnitOfWorkType = "global::Pragmatic.Persistence.Repository.IUnitOfWork";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/RecycleBin";
    protected override string? TriggerInfo => $"[RecycleBin(RetentionDays = {model.RetentionDays})] on {model.BoundaryFullTypeName}";

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(model.PurgeJobTypeName, "Job", model.Namespace), ToSourceText());

    protected override bool Validate() => model.HasPurge && !model.PurgeHasNoScheduler;

    /// <summary>The recurring definition's id, the way <c>JobTransform.DeriveJobId</c> derives it for a hand-written job.</summary>
    public static string JobId(RecycleBinModel model) => I18nNamingHelper.ToKebabCase($"Purge{model.BoundaryShortName}RecycleBin");

    public override void RenderFile()
    {
        AddUsing("System.Linq");
        AppendNamespace(model.Namespace);
        AppendLine();

        XmlSummary(
            $"SG-generated retention job of the recycle bin of <see cref=\"global::{model.BoundaryFullTypeName}\"/>: deletes for good the rows "
            + $"deleted more than {model.RetentionDays} day(s) ago, or the days <c>{model.RetentionConfigurationKey}</c> sets.");
        AppendLine($"[global::Pragmatic.Jobs.Attributes.RecurringJob(\"{StringHelper.CSharpLiteral(model.PurgeCron)}\", Id = \"{JobId(model)}\")]");
        Class(model.PurgeJobTypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            interfaces: new List<string> { "global::Pragmatic.Jobs.IJob" });
    }

    private void RenderBody()
    {
        var logger = $"global::Microsoft.Extensions.Logging.ILogger<{model.PurgeJobTypeName}>";
        AppendLine("private readonly global::System.IServiceProvider _services;");
        AppendLine($"private readonly {UnitOfWorkType} _unitOfWork;");
        AppendLine($"private readonly {ToggleType} _toggle;");
        AppendLine("private readonly global::Pragmatic.Temporal.Clock.IClock _clock;");
        AppendLine($"private readonly {logger} _logger;");
        AppendLine();
        AppendLine($"public {model.PurgeJobTypeName}(");
        IncreaseIndent();
        AppendLine("global::System.IServiceProvider services,");
        // Keyed by the boundary, as every store registers its unit of work: a module with two boundaries has two.
        AppendLine($"[global::Microsoft.Extensions.DependencyInjection.FromKeyedServices(typeof(global::{model.BoundaryFullTypeName}))] {UnitOfWorkType} unitOfWork,");
        AppendLine($"{ToggleType} toggle,");
        AppendLine("global::Pragmatic.Temporal.Clock.IClock clock,");
        AppendLine($"{logger} logger)");
        DecreaseIndent();
        Block(() =>
        {
            AppendLine("_services = services;");
            AppendLine("_unitOfWork = unitOfWork;");
            AppendLine("_toggle = toggle;");
            AppendLine("_clock = clock;");
            AppendLine("_logger = logger;");
        });
        AppendLine();

        XmlSummary($"The retention in days: <c>{model.RetentionConfigurationKey}</c> when the configuration sets it, {model.RetentionDays} otherwise.");
        AppendLine("public int RetentionDays()");
        Block(() =>
        {
            AppendLine("var configuration = (global::Microsoft.Extensions.Configuration.IConfiguration?)_services.GetService(typeof(global::Microsoft.Extensions.Configuration.IConfiguration));");
            AppendLine($"return int.TryParse(configuration?[\"{model.RetentionConfigurationKey}\"], global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out var days) ? days : {model.RetentionDays};");
        });
        AppendLine();

        AppendLine("public async global::System.Threading.Tasks.Task ExecuteAsync(global::Pragmatic.Jobs.JobContext context, global::System.Threading.CancellationToken ct)");
        Block(RenderExecute);
        AppendLine();
        RenderLog();
    }

    private void RenderExecute()
    {
        AppendLine("var days = RetentionDays();");
        AppendLine("if (days <= 0)");
        IncreaseIndent();
        AppendLine("return;");
        DecreaseIndent();
        AppendLine();
        AppendLine("var cutoff = _clock.UtcNow.AddDays(-days);");
        AppendLine("var purged = 0;");
        AppendLine("var kept = 0;");
        AppendLine("using var __raw = _toggle.UseMode(global::Pragmatic.Persistence.Query.Filters.FilterMode.Raw);");

        for (var i = 0; i < model.Types.Count; i++)
            RenderType(model.Types[i], i);

        AppendLine();
        AppendLine("LogPurged(purged, kept);");
    }

    private void RenderType(RecycleBinTypeModel type, int i)
    {
        AppendLine();
        Block(() =>
        {
            AppendLine($"var __rows = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Pragmatic.Persistence.Repository.IRepository<{type.FullTypeName}>>(_services);");
            AppendLine($"var __expired = await __rows.FindAsync(global::Pragmatic.Specification.Spec<{type.FullTypeName}>.Where(__row => __row.IsDeleted && __row.DeletedAt != null && __row.DeletedAt < cutoff), ct).ConfigureAwait(false);");
            AppendLine("var __removed = 0;");
            AppendLine("foreach (var __row in __expired)");
            Block(() =>
            {
                AppendLine("ct.ThrowIfCancellationRequested();");
                for (var j = 0; j < type.Referrers.Count; j++)
                    RenderReferrerCheck(type.Referrers[j], j);

                AppendLine("using (global::Pragmatic.Persistence.Entity.SoftDeleteScope.Suspend())");
                IncreaseIndent();
                AppendLine("__rows.Remove(__row);");
                DecreaseIndent();
                AppendLine("__removed++;");
            });
            AppendLine();
            AppendLine("if (__removed > 0)");
            Block(() =>
            {
                // Retention is erasure: without the suspension the save would flag the rows again instead of deleting them.
                AppendLine("using (global::Pragmatic.Persistence.Entity.SoftDeleteScope.Suspend())");
                IncreaseIndent();
                AppendLine("await _unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);");
                DecreaseIndent();
                AppendLine("purged += __removed;");
            });
        });
    }

    /// <summary>
    ///     Keeps the row while a referrer points at it. A soft-deletable referrer expired as well does not count: this run deletes it,
    ///     before its parent, since the children come first.
    /// </summary>
    private void RenderReferrerCheck(RecycleBinReferrerModel referrer, int j)
    {
        var holds = referrer.IsSoftDelete
            ? $"__ref.{referrer.ForeignKeyPropertyName} == __key{j} && !(__ref.IsDeleted && __ref.DeletedAt != null && __ref.DeletedAt < cutoff)"
            : $"__ref.{referrer.ForeignKeyPropertyName} == __key{j}";

        AppendLine($"var __key{j} = __row.{referrer.KeyMember};");
        AppendLine($"if (await global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Pragmatic.Persistence.Repository.IReadRepository<{referrer.FullTypeName}>>(_services)");
        AppendLine($"        .ExistsAsync(global::Pragmatic.Specification.Spec<{referrer.FullTypeName}>.Where(__ref => {holds}), ct).ConfigureAwait(false))");
        Block(() =>
        {
            AppendLine("kept++;");
            AppendLine("continue;");
        });
    }

    private void RenderLog()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var purged = GeneratedLogCallSite.Create(
            "LogPurged", "private", "_logger", "Information",
            $"Purged {{PurgedCount}} rows from the recycle bin of {model.BoundaryShortName}; kept {{KeptCount}} that something still points at.",
            [("int", "purgedCount"), ("int", "keptCount")]);
        RenderCallSite(purged, StateName(purged, names));
    }
}
