using System.Globalization;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     Reads one cell into a member's type, invariantly: the generated import calls one of these per column, chosen by the member's type when
///     the application is compiled.
/// </summary>
/// <remarks>
///     A cell is trimmed first, which also drops the tab a CSV export puts before a value starting with <c>=</c>, <c>+</c>, <c>-</c> or
///     <c>@</c> so that a spreadsheet does not read it as a formula: a negative number comes back as the number it was.
/// </remarks>
public static class ImportCell
{
    /// <summary>Whether the cell holds nothing.</summary>
    public static bool IsEmpty(string? cell) => string.IsNullOrWhiteSpace(cell);

    /// <summary>The cell as text, or <c>null</c> when it holds nothing.</summary>
    public static string? Text(string? cell) => IsEmpty(cell) ? null : cell!.Trim();

    /// <summary>Reads a value of a type that parses itself (numbers, dates, <see cref="Guid" />, <see cref="bool" />).</summary>
    public static bool TryRead<T>(string? cell, out T value) where T : IParsable<T>
        => T.TryParse(cell?.Trim(), CultureInfo.InvariantCulture, out value!);

    /// <summary>Reads an enum by its member's name, case ignored; a number, or a name the enum does not declare, does not read.</summary>
    public static bool TryEnum<T>(string? cell, out T value) where T : struct, Enum
    {
        var text = cell?.Trim();
        if (string.IsNullOrEmpty(text) || char.IsDigit(text[0]) || text[0] is '-' or '+')
        {
            value = default;
            return false;
        }

        return Enum.TryParse(text, ignoreCase: true, out value);
    }

    /// <summary>The problem a cell that does not read is reported as.</summary>
    public static ImportProblem Unreadable(string column, string? cell, string expected)
        => new(column, "import.unreadable", $"'{cell?.Trim()}' is not a valid {expected}.");

    /// <summary>The problem a required member with no cell is reported as.</summary>
    public static ImportProblem Missing(string column)
        => new(column, "import.missing", $"'{column}' is required.");
}
