namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>
///     A PostScript calculator function (ISO 32000-1 §7.10.5, type 4): the inputs pushed on an operand stack, the compiled
///     program run over it, the outputs read from the stack's top. Numbers are held as doubles, each marked integer, real or
///     boolean as PostScript types them, since <c>not</c>, <c>and</c>, <c>or</c> and <c>xor</c> are bitwise on integers and
///     logical on booleans. A program that underflows the stack, overflows it, or takes past a step limit stops, and what the
///     stack holds then is the result.
/// </summary>
internal sealed class PostScriptFunction(float[] domain, float[] range, PostScriptInstruction[] code) : PdfFunction(domain, range, range.Length / 2)
{
    // Implementations hold the stack to 100 entries (Table 42's note); a well-formed program needs far fewer.
    private const int MaxStack = 100;
    private const int MaxSteps = 100_000;

    private enum Kind : byte { Integer, Real, Boolean }

    protected override void Compute(ReadOnlySpan<float> input, Span<float> output)
    {
        Span<double> values = stackalloc double[MaxStack];
        Span<Kind> kinds = stackalloc Kind[MaxStack];
        var top = 0;
        foreach (var x in input)
        {
            values[top] = x;
            kinds[top++] = Kind.Real;
        }

        Run(values, kinds, ref top);
        // The outputs are the n entries at the top of the stack, the first output deepest.
        var n = output.Length;
        for (var o = 0; o < n; o++)
        {
            var at = top - n + o;
            output[o] = at >= 0 ? (float)values[at] : 0f;
        }
    }

    private void Run(Span<double> v, Span<Kind> k, ref int top)
    {
        var pc = 0;
        for (var steps = 0; pc < code.Length && steps < MaxSteps; steps++)
        {
            var instruction = code[pc++];
            var op = instruction.Operator;
            var needs = Needs(op);
            if (top < needs)
                return;
            switch (op)
            {
                case PostScriptOperator.Push:
                    if (top == MaxStack)
                        return;
                    v[top] = instruction.Value;
                    k[top++] = instruction.Value == Math.Floor(instruction.Value) && Math.Abs(instruction.Value) < int.MaxValue ? Kind.Integer : Kind.Real;
                    break;
                case PostScriptOperator.JumpIfFalse:
                    if (v[--top] == 0)
                        pc = instruction.Target;
                    break;
                case PostScriptOperator.Jump:
                    pc = instruction.Target;
                    break;
                case PostScriptOperator.True or PostScriptOperator.False:
                    if (top == MaxStack)
                        return;
                    v[top] = op == PostScriptOperator.True ? 1 : 0;
                    k[top++] = Kind.Boolean;
                    break;
                case PostScriptOperator.Dup:
                    if (top == MaxStack)
                        return;
                    (v[top], k[top]) = (v[top - 1], k[top - 1]);
                    top++;
                    break;
                case PostScriptOperator.Exch:
                    (v[top - 1], v[top - 2]) = (v[top - 2], v[top - 1]);
                    (k[top - 1], k[top - 2]) = (k[top - 2], k[top - 1]);
                    break;
                case PostScriptOperator.Pop:
                    top--;
                    break;
                case PostScriptOperator.Copy:
                    var count = (int)v[--top];
                    if (count < 0 || count > top || top + count > MaxStack)
                        return;
                    for (var i = 0; i < count; i++)
                        (v[top + i], k[top + i]) = (v[top - count + i], k[top - count + i]);
                    top += count;
                    break;
                case PostScriptOperator.Index:
                    var index = (int)v[top - 1];
                    if (index < 0 || index > top - 2)
                        return;
                    (v[top - 1], k[top - 1]) = (v[top - 2 - index], k[top - 2 - index]);
                    break;
                case PostScriptOperator.Roll:
                    var shift = (int)v[--top];
                    var span = (int)v[--top];
                    if (span < 0 || span > top)
                        return;
                    Roll(v.Slice(top - span, span), k.Slice(top - span, span), shift);
                    break;
                default:
                    Arithmetic(op, v, k, ref top);
                    break;
            }
        }
    }

    private static void Arithmetic(PostScriptOperator op, Span<double> v, Span<Kind> k, ref int top)
    {
        var b = v[top - 1];
        var kb = k[top - 1];
        if (Needs(op) == 1)
        {
            (v[top - 1], k[top - 1]) = Unary(op, b, kb);
            return;
        }

        var a = v[top - 2];
        var ka = k[top - 2];
        top--;
        (v[top - 1], k[top - 1]) = Binary(op, a, ka, b, kb);
    }

    private static (double, Kind) Unary(PostScriptOperator op, double x, Kind kind) => op switch
    {
        PostScriptOperator.Abs => (Math.Abs(x), kind),
        PostScriptOperator.Neg => (-x, kind),
        PostScriptOperator.Ceiling => (Math.Ceiling(x), kind),
        PostScriptOperator.Floor => (Math.Floor(x), kind),
        PostScriptOperator.Round => (Math.Floor(x + 0.5), kind),
        PostScriptOperator.Truncate => (Math.Truncate(x), kind),
        PostScriptOperator.Cvi => (Math.Truncate(x), Kind.Integer),
        PostScriptOperator.Cvr => (x, Kind.Real),
        PostScriptOperator.Sqrt => (Math.Sqrt(x), Kind.Real),
        PostScriptOperator.Sin => (Math.Sin(x * Math.PI / 180), Kind.Real),
        PostScriptOperator.Cos => (Math.Cos(x * Math.PI / 180), Kind.Real),
        PostScriptOperator.Ln => (Math.Log(x), Kind.Real),
        PostScriptOperator.Log => (Math.Log10(x), Kind.Real),
        PostScriptOperator.Not => kind == Kind.Boolean ? (x == 0 ? 1 : 0, Kind.Boolean) : (~(long)x, Kind.Integer),
        _ => (x, kind),
    };

    private static (double, Kind) Binary(PostScriptOperator op, double a, Kind ka, double b, Kind kb)
    {
        var integers = ka == Kind.Integer && kb == Kind.Integer;
        var number = integers ? Kind.Integer : Kind.Real;
        var logical = ka == Kind.Boolean && kb == Kind.Boolean;
        return op switch
        {
            PostScriptOperator.Add => (a + b, number),
            PostScriptOperator.Sub => (a - b, number),
            PostScriptOperator.Mul => (a * b, number),
            PostScriptOperator.Div => (b == 0 ? 0 : a / b, Kind.Real),
            PostScriptOperator.Idiv => ((long)b == 0 ? 0 : (long)a / (long)b, Kind.Integer),
            PostScriptOperator.Mod => ((long)b == 0 ? 0 : (long)a % (long)b, Kind.Integer),
            PostScriptOperator.Exp => (Math.Pow(a, b), Kind.Real),
            PostScriptOperator.Atan => (Atan(a, b), Kind.Real),
            PostScriptOperator.Eq => (a == b ? 1 : 0, Kind.Boolean),
            PostScriptOperator.Ne => (a != b ? 1 : 0, Kind.Boolean),
            PostScriptOperator.Gt => (a > b ? 1 : 0, Kind.Boolean),
            PostScriptOperator.Ge => (a >= b ? 1 : 0, Kind.Boolean),
            PostScriptOperator.Lt => (a < b ? 1 : 0, Kind.Boolean),
            PostScriptOperator.Le => (a <= b ? 1 : 0, Kind.Boolean),
            PostScriptOperator.And => logical ? (a != 0 && b != 0 ? 1 : 0, Kind.Boolean) : ((long)a & (long)b, Kind.Integer),
            PostScriptOperator.Or => logical ? (a != 0 || b != 0 ? 1 : 0, Kind.Boolean) : ((long)a | (long)b, Kind.Integer),
            PostScriptOperator.Xor => logical ? ((a != 0) ^ (b != 0) ? 1 : 0, Kind.Boolean) : ((long)a ^ (long)b, Kind.Integer),
            PostScriptOperator.Bitshift => (Shift((long)a, (int)b), Kind.Integer),
            _ => (b, kb),
        };
    }

    // The angle of (den, num), the order the operands come in, in degrees from 0 to 360.
    private static double Atan(double num, double den)
    {
        var degrees = Math.Atan2(num, den) * 180 / Math.PI;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    private static long Shift(long value, int by) => by switch
    {
        >= 64 or <= -64 => 0,
        >= 0 => value << by,
        _ => value >> -by,
    };

    // `j` positions upward, the top-most moving to the bottom of the n entries when j is positive.
    private static void Roll(Span<double> values, Span<Kind> kinds, int j)
    {
        var n = values.Length;
        if (n == 0)
            return;
        j = (j % n + n) % n;
        if (j == 0)
            return;
        Span<double> v = stackalloc double[n];
        Span<Kind> k = stackalloc Kind[n];
        for (var i = 0; i < n; i++)
        {
            v[(i + j) % n] = values[i];
            k[(i + j) % n] = kinds[i];
        }

        v.CopyTo(values);
        k.CopyTo(kinds);
    }

    // The operands an operator takes off the stack before it can run.
    private static int Needs(PostScriptOperator op) => op switch
    {
        PostScriptOperator.Push or PostScriptOperator.Jump or PostScriptOperator.True or PostScriptOperator.False => 0,
        PostScriptOperator.Abs or PostScriptOperator.Neg or PostScriptOperator.Ceiling or PostScriptOperator.Floor or PostScriptOperator.Round
            or PostScriptOperator.Truncate or PostScriptOperator.Cvi or PostScriptOperator.Cvr or PostScriptOperator.Sqrt or PostScriptOperator.Sin
            or PostScriptOperator.Cos or PostScriptOperator.Ln or PostScriptOperator.Log or PostScriptOperator.Not or PostScriptOperator.Dup
            or PostScriptOperator.Pop or PostScriptOperator.Copy or PostScriptOperator.Index or PostScriptOperator.JumpIfFalse => 1,
        _ => 2,
    };
}
