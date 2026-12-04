using System.Text;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     The bytes of a <c>data:</c> URI (RFC 2397): base64 when its parameters end in <c>;base64</c>, percent-encoded text
///     otherwise. Its media type is not read: what the bytes are is told by the bytes.
/// </summary>
internal static class SvgDataUri
{
    /// <summary>The bytes <paramref name="href" /> holds; null when it is not a data URI, or its base64 does not decode.</summary>
    public static byte[]? Bytes(string? href)
    {
        var text = href?.Trim();
        if (text is null || !text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return null;
        var comma = text.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0)
            return null;
        var parameters = text.AsSpan(5, comma - 5);
        var payload = text[(comma + 1)..];
        if (!parameters.TrimEnd().EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
            return Unescaped(payload);

        // The decoder skips white space itself: base64 broken across lines, as files often hold it, decodes whole.
        var bytes = new byte[payload.Length / 4 * 3 + 3];
        return Convert.TryFromBase64String(payload, bytes, out var written) ? bytes[..written] : null;
    }

    // Each %XX the byte it names, every other character its UTF-8 bytes; a % not followed by two hex digits is itself.
    private static byte[] Unescaped(string payload)
    {
        var bytes = new List<byte>(payload.Length);
        Span<byte> encoded = stackalloc byte[4];
        for (var i = 0; i < payload.Length; i++)
        {
            if (payload[i] == '%' && i + 2 < payload.Length && Uri.IsHexDigit(payload[i + 1]) && Uri.IsHexDigit(payload[i + 2]))
            {
                bytes.Add((byte)(Uri.FromHex(payload[i + 1]) * 16 + Uri.FromHex(payload[i + 2])));
                i += 2;
                continue;
            }

            var length = char.IsHighSurrogate(payload[i]) && i + 1 < payload.Length
                ? Encoding.UTF8.GetBytes(payload.AsSpan(i++, 2), encoded)
                : Encoding.UTF8.GetBytes(payload.AsSpan(i, 1), encoded);
            for (var b = 0; b < length; b++)
                bytes.Add(encoded[b]);
        }

        return [.. bytes];
    }
}
