namespace Pragmatic.Pdf.Reading;

/// <summary>
///     A date string as ISO 32000-2 §7.9.4 defines it, <c>D:YYYYMMDDHHmmSSOHH'mm'</c>, where everything after the year is
///     optional and the offset is <c>+</c>, <c>-</c> or <c>Z</c>. Read leniently, as readers do: the <c>D:</c> prefix and the
///     apostrophes may be missing. A date with no offset is taken as UTC. Null when the string is not a date.
/// </summary>
internal static class PdfDate
{
    public static DateTimeOffset? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var s = text.Trim().AsSpan();
        if (s.StartsWith("D:"))
            s = s[2..];

        var position = 0;
        if (!Digits(s, ref position, 4, out var year))
            return null;
        var month = Optional(s, ref position, 1);
        var day = Optional(s, ref position, 1);
        var hour = Optional(s, ref position, 0);
        var minute = Optional(s, ref position, 0);
        var second = Optional(s, ref position, 0);

        var offset = TimeSpan.Zero;
        if (position < s.Length && s[position] is '+' or '-')
        {
            var sign = s[position++] == '-' ? -1 : 1;
            var hours = Optional(s, ref position, 0);
            if (position < s.Length && s[position] == '\'')
                position++;
            var minutes = Optional(s, ref position, 0);
            if (hours > 14 || minutes > 59)
                return null;
            offset = sign * new TimeSpan(hours, minutes, 0);
        }

        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59 || second > 59)
            return null;
        var local = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
        var utcTicks = local.Ticks - offset.Ticks; // year 1 at +01:00 falls before the first representable instant
        if (utcTicks < DateTime.MinValue.Ticks || utcTicks > DateTime.MaxValue.Ticks)
            return null;
        return new DateTimeOffset(local, offset);
    }

    private static int Optional(ReadOnlySpan<char> s, ref int position, int fallback)
        => Digits(s, ref position, 2, out var value) ? value : fallback;

    private static bool Digits(ReadOnlySpan<char> s, ref int position, int count, out int value)
    {
        value = 0;
        if (position + count > s.Length)
            return false;
        for (var i = 0; i < count; i++)
        {
            var c = s[position + i];
            if (c is < '0' or > '9')
                return false;
            value = value * 10 + (c - '0');
        }

        position += count;
        return true;
    }
}
