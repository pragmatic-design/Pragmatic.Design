using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>
///     Compiles the text of a PostScript calculator function (ISO 32000-1 §7.10.5) into a flat list of instructions: numbers
///     and operators in order, each <c>{…} if</c> as a jump past its block when the condition is false, each
///     <c>{…} {…} ifelse</c> as a jump to the second block and one past it at the end of the first. Null for a program the
///     grammar does not allow: unbalanced braces, an unknown operator, a block not followed by <c>if</c> or <c>ifelse</c>.
/// </summary>
internal static class PostScriptCompiler
{
    private const int MaxInstructions = 65536;

    private static readonly Dictionary<string, PostScriptOperator> Operators = new(StringComparer.Ordinal)
    {
        ["abs"] = PostScriptOperator.Abs, ["add"] = PostScriptOperator.Add, ["atan"] = PostScriptOperator.Atan,
        ["ceiling"] = PostScriptOperator.Ceiling, ["cos"] = PostScriptOperator.Cos, ["cvi"] = PostScriptOperator.Cvi,
        ["cvr"] = PostScriptOperator.Cvr, ["div"] = PostScriptOperator.Div, ["exp"] = PostScriptOperator.Exp,
        ["floor"] = PostScriptOperator.Floor, ["idiv"] = PostScriptOperator.Idiv, ["ln"] = PostScriptOperator.Ln,
        ["log"] = PostScriptOperator.Log, ["mod"] = PostScriptOperator.Mod, ["mul"] = PostScriptOperator.Mul,
        ["neg"] = PostScriptOperator.Neg, ["round"] = PostScriptOperator.Round, ["sin"] = PostScriptOperator.Sin,
        ["sqrt"] = PostScriptOperator.Sqrt, ["sub"] = PostScriptOperator.Sub, ["truncate"] = PostScriptOperator.Truncate,
        ["and"] = PostScriptOperator.And, ["bitshift"] = PostScriptOperator.Bitshift, ["eq"] = PostScriptOperator.Eq,
        ["false"] = PostScriptOperator.False, ["ge"] = PostScriptOperator.Ge, ["gt"] = PostScriptOperator.Gt,
        ["le"] = PostScriptOperator.Le, ["lt"] = PostScriptOperator.Lt, ["ne"] = PostScriptOperator.Ne,
        ["not"] = PostScriptOperator.Not, ["or"] = PostScriptOperator.Or, ["true"] = PostScriptOperator.True,
        ["xor"] = PostScriptOperator.Xor, ["copy"] = PostScriptOperator.Copy, ["dup"] = PostScriptOperator.Dup,
        ["exch"] = PostScriptOperator.Exch, ["index"] = PostScriptOperator.Index, ["pop"] = PostScriptOperator.Pop,
        ["roll"] = PostScriptOperator.Roll,
    };

    public static PostScriptInstruction[]? Compile(ReadOnlySpan<byte> text)
    {
        var tokens = Tokens(Encoding.Latin1.GetString(text));
        var at = 0;
        // The program is one block; anything before its brace or after its end is not part of it.
        while (at < tokens.Count && tokens[at] != "{")
            at++;
        if (at == tokens.Count)
            return null;
        at++;
        var code = new List<PostScriptInstruction>();
        return Block(tokens, ref at, code) ? [.. code] : null;
    }

    // The block's body, from after its opening brace, appended to `code`; true when it closes and is well formed.
    private static bool Block(List<string> tokens, ref int at, List<PostScriptInstruction> code)
    {
        var pending = new List<List<PostScriptInstruction>>(2);
        while (at < tokens.Count)
        {
            if (code.Count > MaxInstructions)
                return false;
            var token = tokens[at++];
            switch (token)
            {
                case "}":
                    return pending.Count == 0;
                case "{":
                    var inner = new List<PostScriptInstruction>();
                    if (!Block(tokens, ref at, inner) || pending.Count == 2)
                        return false;
                    pending.Add(inner);
                    continue;
                case "if":
                    if (pending.Count != 1)
                        return false;
                    code.Add(new PostScriptInstruction(PostScriptOperator.JumpIfFalse, Target: code.Count + 1 + pending[0].Count));
                    Append(code, pending[0]);
                    pending.Clear();
                    continue;
                case "ifelse":
                    if (pending.Count != 2)
                        return false;
                    var elseAt = code.Count + 1 + pending[0].Count + 1;
                    code.Add(new PostScriptInstruction(PostScriptOperator.JumpIfFalse, Target: elseAt));
                    Append(code, pending[0]);
                    code.Add(new PostScriptInstruction(PostScriptOperator.Jump, Target: elseAt + pending[1].Count));
                    Append(code, pending[1]);
                    pending.Clear();
                    continue;
            }

            if (pending.Count > 0)
                return false; // a block must be followed by its if or ifelse
            if (Operators.TryGetValue(token, out var op))
                code.Add(new PostScriptInstruction(op));
            else if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number))
                code.Add(new PostScriptInstruction(PostScriptOperator.Push, number));
            else
                return false;
        }

        return false;
    }

    // A block's code moved to where it is placed: its jumps are relative to its own start.
    private static void Append(List<PostScriptInstruction> code, List<PostScriptInstruction> block)
    {
        var offset = code.Count;
        foreach (var instruction in block)
            code.Add(instruction.Operator is PostScriptOperator.Jump or PostScriptOperator.JumpIfFalse
                ? instruction with { Target = instruction.Target + offset }
                : instruction);
    }

    private static List<string> Tokens(string text)
    {
        var tokens = new List<string>();
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var c = i < text.Length ? text[i] : ' ';
            var brace = c is '{' or '}';
            if (char.IsWhiteSpace(c) || brace || c == '%')
            {
                if (start >= 0)
                    tokens.Add(text[start..i]);
                start = -1;
                if (brace)
                    tokens.Add(c.ToString());
                else if (c == '%')
                    while (i + 1 < text.Length && text[i + 1] is not ('\r' or '\n'))
                        i++;
                continue;
            }

            if (start < 0)
                start = i;
        }

        return tokens;
    }
}
