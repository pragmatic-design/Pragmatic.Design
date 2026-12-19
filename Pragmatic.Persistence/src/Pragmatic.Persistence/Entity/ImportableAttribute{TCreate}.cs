using Pragmatic.Persistence.Interchange;

namespace Pragmatic.Persistence.Entity;

/// <summary>
///     Imports the entity from a file: each row becomes a <typeparamref name="TCreate" /> mutation, invoked as a write through the API is,
///     so validation, permissions and the audit trail are the same.
/// </summary>
/// <typeparam name="TCreate">The mutation that creates one record from one row.</typeparam>
/// <remarks>
///     <para>
///         The generator maps each column to a member of the mutation by name, in code it writes: a header that names no member is reported,
///         not ignored. It writes an <c>Import{Entity}Action</c> behind <c>POST /api/{boundary}/{entities}/import</c> (a file, and
///         <c>dryRun=true</c> to read the report without writing) and the entity's <c>Import</c> permission that guards it.
///     </para>
///     <para>
///         Each row stands alone: it is invoked and saved on its own, so a row refused at row 40 leaves the first 39 written, and the report
///         says which rows were created and which refused, and why.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public class ImportableAttribute<TCreate> : Attribute
{
    /// <summary>The formats the import reads.</summary>
    public InterchangeFormat Formats { get; set; } = InterchangeFormat.All;

    /// <summary>The most rows one file may hold; a larger file is refused before any row is read.</summary>
    public int MaxRows { get; set; } = 100_000;

    /// <summary>How many rows one round of the real run invokes before it reports progress.</summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>
    ///     Above this many rows the real run is a job, and the request answers with the run to follow; <c>0</c>, the default, never. Needs
    ///     <c>Pragmatic.Jobs</c> and <c>Pragmatic.Storage</c>, which keep the file and the run's progress.
    /// </summary>
    public int JobAboveRows { get; set; }
}
