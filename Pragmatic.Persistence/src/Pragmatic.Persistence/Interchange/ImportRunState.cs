namespace Pragmatic.Persistence.Interchange;

/// <summary>Where an import stands.</summary>
public enum ImportRunState
{
    /// <summary>The file is kept and the job is waiting to run.</summary>
    Queued,

    /// <summary>The job is reading rows; <see cref="ImportRun.Processed" /> says how many so far.</summary>
    Running,

    /// <summary>Every row was read; <see cref="ImportRun.Report" /> says what was done with each.</summary>
    Completed,

    /// <summary>The run stopped before the end; <see cref="ImportRun.Failure" /> says why, and the rows already written stay.</summary>
    Failed,
}
