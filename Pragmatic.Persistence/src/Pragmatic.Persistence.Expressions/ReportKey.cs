namespace Pragmatic.Persistence.Expressions;

/// <summary>
///     The key a report query groups its rows by (#1145): up to <see cref="Parts" /> parts, each in the slot of its kind. A query known only at
///     runtime cannot name a key type of its own, and building one would mean reflection; a type with a slot per kind and position is known to
///     every engine, so EF Core and the Sql engine group by it as by any object of columns.
/// </summary>
/// <remarks>
///     Part <c>i</c> fills exactly one of <c>Ti</c>, <c>Li</c>, <c>Di</c>, <c>Bi</c>, <c>Gi</c>; the others stay unset and are not part of the
///     grouping. Text in <c>T</c>, integers, enums and date buckets in <c>L</c>, other numbers in <c>D</c>, booleans in <c>B</c>, identifiers in
///     <c>G</c>. Here, in a library every engine references, because the Sql engine's planner recognises the type.
/// </remarks>
public sealed class ReportKey
{
    /// <summary>The most parts a key has.</summary>
    public const int Parts = 4;

    /// <summary>Part 0, text.</summary>
    public string? T0 { get; set; }

    /// <summary>Part 1, text.</summary>
    public string? T1 { get; set; }

    /// <summary>Part 2, text.</summary>
    public string? T2 { get; set; }

    /// <summary>Part 3, text.</summary>
    public string? T3 { get; set; }

    /// <summary>Part 0, an integer, an enum or a date bucket.</summary>
    public long? L0 { get; set; }

    /// <summary>Part 1, an integer, an enum or a date bucket.</summary>
    public long? L1 { get; set; }

    /// <summary>Part 2, an integer, an enum or a date bucket.</summary>
    public long? L2 { get; set; }

    /// <summary>Part 3, an integer, an enum or a date bucket.</summary>
    public long? L3 { get; set; }

    /// <summary>Part 0, a number that is not an integer.</summary>
    public decimal? D0 { get; set; }

    /// <summary>Part 1, a number that is not an integer.</summary>
    public decimal? D1 { get; set; }

    /// <summary>Part 2, a number that is not an integer.</summary>
    public decimal? D2 { get; set; }

    /// <summary>Part 3, a number that is not an integer.</summary>
    public decimal? D3 { get; set; }

    /// <summary>Part 0, a boolean.</summary>
    public bool? B0 { get; set; }

    /// <summary>Part 1, a boolean.</summary>
    public bool? B1 { get; set; }

    /// <summary>Part 2, a boolean.</summary>
    public bool? B2 { get; set; }

    /// <summary>Part 3, a boolean.</summary>
    public bool? B3 { get; set; }

    /// <summary>Part 0, an identifier.</summary>
    public Guid? G0 { get; set; }

    /// <summary>Part 1, an identifier.</summary>
    public Guid? G1 { get; set; }

    /// <summary>Part 2, an identifier.</summary>
    public Guid? G2 { get; set; }

    /// <summary>Part 3, an identifier.</summary>
    public Guid? G3 { get; set; }
}
