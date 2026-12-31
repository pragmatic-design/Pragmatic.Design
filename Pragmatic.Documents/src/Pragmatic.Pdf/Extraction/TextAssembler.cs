using System.Text;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     Pieces of shown text to lines, as they arrive in content order: a break where the next piece leaves the baseline (more
///     than half the size off it, or far back along it), a space where it leaves a gap of more than a fifth of the size along
///     it. Spaces the content shows itself are kept as they are. Pieces are not kept: the text grows, nothing else does.
/// </summary>
internal sealed class TextAssembler(StringBuilder builder) : ITextSink
{
    private readonly int _start = builder.Length;
    private PositionedText? _previous;

    public void Add(in PositionedText piece)
    {
        if (piece.Text.Length == 0)
        {
            if (_previous is { } p && !piece.IsWordSpace)
                _previous = p with { EndX = piece.EndX, EndY = piece.EndY }; // an unknown glyph still takes its room
            else if (piece.IsWordSpace)
                _previous = _previous is { } q ? q with { EndX = piece.EndX, EndY = piece.EndY, Text = " " } : piece with { Text = " " };
            return;
        }

        if (_previous is { } last)
        {
            var size = Math.Max(Math.Max(last.Size, piece.Size), 1e-6);
            var dx = last.EndX - last.StartX;
            var dy = last.EndY - last.StartY;
            var length = Math.Sqrt(dx * dx + dy * dy);
            var (ux, uy) = length > 1e-9 ? (dx / length, dy / length) : (1.0, 0.0);
            var gx = piece.StartX - last.EndX;
            var gy = piece.StartY - last.EndY;
            var along = gx * ux + gy * uy;
            var across = Math.Abs(-gx * uy + gy * ux);
            if (across > 0.5 * size || along < -1.5 * size)
            {
                TrimTrailingSpaces();
                builder.Append('\n');
            }
            else if (along > 0.2 * size && builder.Length > _start && builder[^1] != ' ' && builder[^1] != '\n' && piece.Text[0] != ' ')
            {
                builder.Append(' ');
            }
        }

        builder.Append(piece.Text);
        _previous = piece;
    }

    public void Finish() => TrimTrailingSpaces();

    private void TrimTrailingSpaces()
    {
        while (builder.Length > _start && builder[^1] == ' ')
            builder.Length--;
    }
}
