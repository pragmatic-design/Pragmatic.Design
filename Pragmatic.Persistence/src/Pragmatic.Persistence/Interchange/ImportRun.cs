namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     An import, as its caller follows it: done at once for a file small enough, or a job whose progress is read through the entity's
///     <c>imports/{id}</c> route.
/// </summary>
/// <param name="Id">The run.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Total">The rows the file holds.</param>
/// <param name="Processed">The rows read so far.</param>
/// <param name="Report">What was done with each row, once <see cref="ImportRunState.Completed" />, or a dry run's at once.</param>
/// <param name="Failure">Why a <see cref="ImportRunState.Failed" /> run stopped.</param>
public sealed record ImportRun(Guid Id, ImportRunState State, int Total, int Processed, ImportReport? Report, string? Failure = null);
