using System.Text;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Changes a file the way a broken or hostile one differs from a good one, from a seeded generator so a failure is the
///     same input on every run: bytes overwritten, numbers made extreme, ranges cut out or repeated, and the words of the
///     content syntax put where they do not belong.
/// </summary>
internal static class Mutator
{
    private static readonly string[] Numbers = ["0", "-1", "2147483647", "-2147483648", "99999.99", "0.00001", "1e5", "4294967296"];

    private static readonly string[] Words =
    [
        " q ", " Q ", " cm ", " re ", " f ", " W n ", " BT ", " ET ", " Tj ", " TJ ", " Do ", " sh ", " BI ", " ID ", " EI ", " gs ",
        " /Pattern cs ", " scn ", " ] ", " [ ", " >> ", " << ", " endstream ", " obj ", " R ", " BDC ", " EMC ", " { ", " } ", " d ",
    ];

    public static byte[] Mutate(byte[] original, Random random)
    {
        var bytes = new List<byte>(original);
        var changes = random.Next(1, 5);
        for (var i = 0; i < changes && bytes.Count > 0; i++)
        {
            switch (random.Next(5))
            {
                case 0:
                    for (var n = random.Next(1, 9); n > 0; n--)
                        bytes[random.Next(bytes.Count)] = (byte)random.Next(256);
                    break;
                case 1:
                    ReplaceNumber(bytes, random);
                    break;
                case 2:
                {
                    var at = random.Next(bytes.Count);
                    bytes.RemoveRange(at, Math.Min(random.Next(1, 65), bytes.Count - at));
                    break;
                }
                case 3:
                {
                    var at = random.Next(bytes.Count);
                    var range = bytes.GetRange(at, Math.Min(random.Next(1, 257), bytes.Count - at));
                    for (var copies = random.Next(1, 4); copies > 0; copies--)
                        bytes.InsertRange(random.Next(bytes.Count), range);
                    break;
                }
                default:
                    bytes.InsertRange(random.Next(bytes.Count), Encoding.ASCII.GetBytes(Words[random.Next(Words.Length)]));
                    break;
            }
        }

        return [.. bytes];
    }

    // A run of digits from a random place onwards, if there is one, replaced by an extreme number.
    private static void ReplaceNumber(List<byte> bytes, Random random)
    {
        var start = random.Next(bytes.Count);
        while (start < bytes.Count && !char.IsAsciiDigit((char)bytes[start]))
            start++;
        var end = start;
        while (end < bytes.Count && (char.IsAsciiDigit((char)bytes[end]) || bytes[end] == (byte)'.'))
            end++;
        if (end == start)
            return;
        bytes.RemoveRange(start, end - start);
        bytes.InsertRange(start, Encoding.ASCII.GetBytes(Numbers[random.Next(Numbers.Length)]));
    }
}
