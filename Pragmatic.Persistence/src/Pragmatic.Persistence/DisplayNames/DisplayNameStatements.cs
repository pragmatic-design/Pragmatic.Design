namespace Pragmatic.Persistence.DisplayNames;

/// <summary>
///     The statements of one <c>[HasDisplayName]</c> entity in one SQL dialect, written by the generator: each names the default culture with
///     <see cref="CultureMarker" />, which <see cref="In" /> replaces with the culture of the scope that runs them. Parameters are written
///     <c>@p0</c>, <c>@p1</c>…, each once, in order.
/// </summary>
/// <remarks>
///     A recompute runs in batches of keys: <see cref="FirstBatchEnd" /> (or <see cref="NextBatchEnd" /> after a key) reads the last key of the
///     batch, then <see cref="FirstBatch" /> (or <see cref="NextBatch" />) writes the batch's names; a null end means there is nothing left. Their
///     parameters are the tenant, when the entity has one, then the key the batch starts after.
/// </remarks>
public sealed class DisplayNameStatements
{
    /// <summary>What the statements spell where the default culture goes: no pattern can (its JSON escapes the hyphen).</summary>
    public const string CultureMarker = "x-pragmatic-culture";

    /// <summary>The <c>UPDATE</c> of one row's name, its key <c>@p0</c>.</summary>
    public required string Recompute { get; init; }

    /// <summary>The <c>SELECT</c> of one row's name (the JSON of a <c>LocalizedString</c>), its key <c>@p0</c>.</summary>
    public required string Read { get; init; }

    /// <summary>The last key of the first batch; null when there is no row.</summary>
    public required string FirstBatchEnd { get; init; }

    /// <summary>The <c>UPDATE</c> of the first batch.</summary>
    public required string FirstBatch { get; init; }

    /// <summary>The last key of the batch after a key; null when there is no row after it.</summary>
    public required string NextBatchEnd { get; init; }

    /// <summary>The <c>UPDATE</c> of the batch after a key.</summary>
    public required string NextBatch { get; init; }

    /// <summary>The statements that create the triggers keeping names in step with the tables a token reads; run after <see cref="DropTriggers" />.</summary>
    public required IReadOnlyList<string> Triggers { get; init; }

    /// <summary>The statements that drop those triggers, each harmless when the trigger does not exist.</summary>
    public required IReadOnlyList<string> DropTriggers { get; init; }

    /// <summary>The statements with <paramref name="culture" /> (a culture name: letters, digits and hyphens) as the default culture.</summary>
    public DisplayNameStatements In(string culture)
    {
        Ensure.Ensure.ThrowIfNullOrEmpty(culture);
        if (culture.Length > 35 || culture.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-')))
            throw new ArgumentException($"'{culture}' is not a culture name", nameof(culture));
        return new DisplayNameStatements
        {
            Recompute = Put(Recompute, culture),
            Read = Read,
            FirstBatchEnd = FirstBatchEnd,
            FirstBatch = Put(FirstBatch, culture),
            NextBatchEnd = NextBatchEnd,
            NextBatch = Put(NextBatch, culture),
            Triggers = [.. Triggers.Select(t => Put(t, culture))],
            DropTriggers = DropTriggers,
        };
    }

    private static string Put(string sql, string culture) => sql.Replace(CultureMarker, culture, StringComparison.Ordinal);
}
