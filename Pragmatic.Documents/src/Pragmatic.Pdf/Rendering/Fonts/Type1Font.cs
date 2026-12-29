using System.Globalization;
using System.Numerics;
using System.Text;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Extraction;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     A Type 1 font program as a PDF embeds it in <c>FontFile</c> (Adobe Type 1 Font Format, ISO 32000-1 §9.9): the clear
///     text with the font matrix, then the eexec-encrypted private part, binary or hexadecimal, with the subroutines and the
///     charstrings, each encrypted again. A stray PFB segment header is read past. Glyphs are numbered in the order their
///     charstrings appear, and found by name.
/// </summary>
internal sealed class Type1Font : IGlyphProgram
{
    private const ushort EexecKey = 55665;
    private const ushort CharStringKey = 4330;

    private readonly Dictionary<string, int> _glyphsByName = new(StringComparer.Ordinal);
    private readonly List<byte[]> _charStrings = [];
    private readonly Dictionary<int, byte[]> _subroutines = [];
    private readonly Matrix3x2 _fontMatrix;

    private Type1Font(ReadOnlySpan<byte> program)
    {
        program = WithoutSegmentHeaders(program);
        BuiltInEncoding = Type1Encoding.Read(program);
        var eexec = program.IndexOf("eexec"u8);
        if (eexec < 0)
            throw new FontFormatException("The Type 1 program has no eexec section.");
        _fontMatrix = FontMatrix(program[..eexec]) ?? new Matrix3x2(0.001f, 0, 0, 0.001f, 0, 0);

        var start = eexec + 5;
        while (start < program.Length && program[start] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            start++;
        var encrypted = program[start..];
        var binary = IsBinary(encrypted) ? encrypted.ToArray() : FromHex(encrypted);
        Decrypt(binary, EexecKey, 4, out var plain);
        ReadPrivate(plain);
        if (_charStrings.Count == 0)
            throw new FontFormatException("The Type 1 program holds no charstrings.");
    }

    public static Type1Font Parse(ReadOnlySpan<byte> program) => new(program);

    public int GlyphCount => _charStrings.Count;

    /// <summary>The program's own encoding, code to glyph name, from its clear text; null when it has none to read.</summary>
    public string?[]? BuiltInEncoding { get; }

    /// <summary>The glyph a name stands for, or -1 when the program has no charstring by that name.</summary>
    public int GlyphByName(string name) => _glyphsByName.TryGetValue(name, out var glyph) ? glyph : -1;

    public Matrix3x2 FontMatrixOf(int glyph) => _fontMatrix;

    public void AppendOutline(int glyph, VectorPath path, Matrix3x2 transform)
    {
        if ((uint)glyph >= (uint)_charStrings.Count)
            return;
        var accent = Type1CharString.Run(_charStrings[glyph], path, transform, _subroutines);
        if (accent is not { } seac)
            return;

        // seac: the base at the origin, the accent moved by its offset less its own side bearing (Type 1 Font Format §6.4).
        if (CffFont.StandardEncodingName(seac.Base) is { } baseName && GlyphByName(baseName) is >= 0 and var baseGlyph)
            Type1CharString.Run(_charStrings[baseGlyph], path, transform, _subroutines);
        if (CffFont.StandardEncodingName(seac.Accent) is { } accentName && GlyphByName(accentName) is >= 0 and var accentGlyph)
            Type1CharString.Run(_charStrings[accentGlyph], path, Matrix3x2.CreateTranslation(seac.Dx, seac.Dy) * transform, _subroutines);
    }

    // A PFB file is cut into segments, each behind a six-byte header (0x80, type, length); a PDF should hold the bare program
    // but some embed the file as it was.
    private static ReadOnlySpan<byte> WithoutSegmentHeaders(ReadOnlySpan<byte> program)
    {
        if (program.Length < 6 || program[0] != 0x80)
            return program;
        var parts = new List<byte>(program.Length);
        var at = 0;
        while (at + 6 <= program.Length && program[at] == 0x80 && program[at + 1] is 1 or 2)
        {
            var length = program[at + 2] | (program[at + 3] << 8) | (program[at + 4] << 16) | (program[at + 5] << 24);
            at += 6;
            if (length < 0 || length > program.Length - at)
                length = program.Length - at;
            for (var i = 0; i < length; i++)
                parts.Add(program[at + i]);
            at += length;
        }

        return parts.ToArray();
    }

    // The binary form is told from the hexadecimal one by its first four bytes (Type 1 Font Format §7.2).
    private static bool IsBinary(ReadOnlySpan<byte> data)
    {
        for (var i = 0; i < 4 && i < data.Length; i++)
        {
            if (!Uri.IsHexDigit((char)data[i]))
                return true;
        }

        return false;
    }

    private static byte[] FromHex(ReadOnlySpan<byte> data)
    {
        var bytes = new List<byte>(data.Length / 2);
        var high = -1;
        foreach (var b in data)
        {
            if (b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
                continue;
            if (!Uri.IsHexDigit((char)b))
                break;
            var value = Uri.FromHex((char)b);
            if (high < 0)
            {
                high = value;
                continue;
            }

            bytes.Add((byte)((high << 4) | value));
            high = -1;
        }

        return [.. bytes];
    }

    /// <summary>Decrypts in place (Type 1 Font Format §7.1); the first <paramref name="skip" /> plain bytes are random and dropped.</summary>
    internal static void Decrypt(byte[] data, ushort key, int skip, out ReadOnlySpan<byte> plain)
    {
        var r = key;
        for (var i = 0; i < data.Length; i++)
        {
            var cipher = data[i];
            data[i] = (byte)(cipher ^ (r >> 8));
            r = (ushort)((cipher + r) * 52845 + 22719);
        }

        plain = skip < data.Length ? data.AsSpan(skip) : [];
    }

    private static Matrix3x2? FontMatrix(ReadOnlySpan<byte> clear)
    {
        var at = clear.IndexOf("/FontMatrix"u8);
        if (at < 0)
            return null;
        var rest = clear[(at + 11)..];
        var open = rest.IndexOfAny("[{"u8);
        var close = rest.IndexOfAny("]}"u8);
        if (open < 0 || close < open)
            return null;
        var parts = Encoding.ASCII.GetString(rest[(open + 1)..close]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 6)
            return null;
        var v = new float[6];
        for (var i = 0; i < 6; i++)
        {
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || !float.IsFinite(v[i]))
                return null;
        }

        return new Matrix3x2(v[0], v[1], v[2], v[3], v[4], v[5]);
    }

    // The private part read as tokens: /lenIV, then each "dup index length RD <bytes>" of Subrs and each
    // "/name length RD <bytes>" of CharStrings, RD standing for whatever word the font defined (RD or -|).
    private void ReadPrivate(ReadOnlySpan<byte> data)
    {
        var lenIV = 4;
        var inCharStrings = false;
        string? previous = null, beforePrevious = null, third = null;
        var at = 0;
        while (Token(data, ref at) is { } token)
        {
            if (token == "/lenIV" && Token(data, ref at) is { } value && int.TryParse(value, CultureInfo.InvariantCulture, out var iv))
            {
                lenIV = iv;
                continue;
            }

            if (token == "/CharStrings")
                inCharStrings = true;

            if (token is "RD" or "-|" && int.TryParse(previous, CultureInfo.InvariantCulture, out var length) && length >= 0)
            {
                at++; // the single space before the binary data
                if (length > data.Length - at)
                    break;
                var bytes = data.Slice(at, length).ToArray();
                at += length;
                var charString = Plain(bytes, lenIV);
                if (inCharStrings && beforePrevious is ['/', .. var name])
                {
                    if (_glyphsByName.TryAdd(name, _charStrings.Count))
                        _charStrings.Add(charString);
                }
                else if (!inCharStrings && third == "dup" && int.TryParse(beforePrevious, CultureInfo.InvariantCulture, out var index))
                {
                    _subroutines[index] = charString;
                }

                (third, beforePrevious, previous) = (null, null, null);
                continue;
            }

            (third, beforePrevious, previous) = (beforePrevious, previous, token);
        }
    }

    private static byte[] Plain(byte[] encrypted, int lenIV)
    {
        if (lenIV < 0)
            return encrypted;
        Decrypt(encrypted, CharStringKey, lenIV, out var plain);
        return plain.ToArray();
    }

    // A word of the private part: a run of anything but white space and the PostScript delimiters, a name keeping its slash.
    private static string? Token(ReadOnlySpan<byte> data, ref int at)
    {
        while (at < data.Length && data[at] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or 0)
            at++;
        if (at >= data.Length)
            return null;
        var start = at;
        if (data[at] is (byte)'[' or (byte)']' or (byte)'{' or (byte)'}')
            return ((char)data[at++]).ToString();
        at++;
        while (at < data.Length && data[at] is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or 0 or (byte)'[' or (byte)']'
                   or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'(' or (byte)')'))
            at++;
        return Encoding.Latin1.GetString(data[start..at]);
    }
}
