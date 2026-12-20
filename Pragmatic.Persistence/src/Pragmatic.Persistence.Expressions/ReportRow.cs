namespace Pragmatic.Persistence.Expressions;

/// <summary>
///     A row of a report query's result (#1145): its columns in order, the key's parts first and the aggregates after, up to
///     <see cref="Columns" />. Like <see cref="ReportKey" />, a type every engine knows, so a projection composed at runtime has something to be
///     read into without a type built for it.
/// </summary>
public sealed class ReportRow
{
    /// <summary>The most columns a row has: <see cref="ReportKey.Parts" /> parts and eight aggregates.</summary>
    public const int Columns = 12;

    /// <summary>Column 0.</summary>
    public object? V0 { get; set; }

    /// <summary>Column 1.</summary>
    public object? V1 { get; set; }

    /// <summary>Column 2.</summary>
    public object? V2 { get; set; }

    /// <summary>Column 3.</summary>
    public object? V3 { get; set; }

    /// <summary>Column 4.</summary>
    public object? V4 { get; set; }

    /// <summary>Column 5.</summary>
    public object? V5 { get; set; }

    /// <summary>Column 6.</summary>
    public object? V6 { get; set; }

    /// <summary>Column 7.</summary>
    public object? V7 { get; set; }

    /// <summary>Column 8.</summary>
    public object? V8 { get; set; }

    /// <summary>Column 9.</summary>
    public object? V9 { get; set; }

    /// <summary>Column 10.</summary>
    public object? V10 { get; set; }

    /// <summary>Column 11.</summary>
    public object? V11 { get; set; }

    /// <summary>Column <paramref name="index" />.</summary>
    public object? this[int index]
    {
        get => index switch
        {
            0 => V0, 1 => V1, 2 => V2, 3 => V3, 4 => V4, 5 => V5, 6 => V6, 7 => V7, 8 => V8, 9 => V9, 10 => V10, 11 => V11,
            _ => throw OutOfRange(index),
        };
        set
        {
            switch (index)
            {
                case 0: V0 = value; break;
                case 1: V1 = value; break;
                case 2: V2 = value; break;
                case 3: V3 = value; break;
                case 4: V4 = value; break;
                case 5: V5 = value; break;
                case 6: V6 = value; break;
                case 7: V7 = value; break;
                case 8: V8 = value; break;
                case 9: V9 = value; break;
                case 10: V10 = value; break;
                case 11: V11 = value; break;
                default: throw OutOfRange(index);
            }
        }
    }

    private static ArgumentOutOfRangeException OutOfRange(int index) => new(nameof(index), index, $"A report row has {Columns} columns.");
}
