using System.Text.Json;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     An import run as the progress its job reports (#1142): written by the job as it reads rows and once it ends, and read back by the
///     entity's <c>imports/{id}</c> route.
/// </summary>
public static class ImportRuns
{
    /// <summary>The run as the job reports it.</summary>
    public static string Write(ImportRun run)
    {
        Ensure.Ensure.ThrowIfNull(run);
        return JsonSerializer.Serialize(run, ImportRunJsonContext.Default.ImportRun);
    }

    /// <summary>
    ///     The run of job <paramref name="id" />: what it last reported, or, before it reported, where the job stands. <paramref name="status" />
    ///     is the job's own, by name; <paramref name="error" /> is why a failed job stopped.
    /// </summary>
    public static ImportRun Read(Guid id, string? progress, string status, string? error)
    {
        var reported = progress is null ? null : JsonSerializer.Deserialize(progress, ImportRunJsonContext.Default.ImportRun);
        return status switch
        {
            // A job that stopped before it reported its end: the rows it wrote stay, and the reason is the job's.
            "Failed" or "Cancelled" when reported?.State is not ImportRunState.Completed
                => new ImportRun(id, ImportRunState.Failed, reported?.Total ?? 0, reported?.Processed ?? 0, null, error ?? status),
            _ when reported is not null => reported with { Id = id },
            "Pending" => new ImportRun(id, ImportRunState.Queued, 0, 0, null),
            _ => new ImportRun(id, ImportRunState.Running, 0, 0, null),
        };
    }
}
