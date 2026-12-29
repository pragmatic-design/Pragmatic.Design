namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>
///     An instruction of a compiled PostScript calculator program (ISO 32000-1 §7.10.5, Table 42): the operators the
///     language allows, and three of this compiler's own, a number to push and the two jumps <c>if</c> and <c>ifelse</c>
///     become.
/// </summary>
internal enum PostScriptOperator : byte
{
    Push,
    JumpIfFalse,
    Jump,
    Abs,
    Add,
    Atan,
    Ceiling,
    Cos,
    Cvi,
    Cvr,
    Div,
    Exp,
    Floor,
    Idiv,
    Ln,
    Log,
    Mod,
    Mul,
    Neg,
    Round,
    Sin,
    Sqrt,
    Sub,
    Truncate,
    And,
    Bitshift,
    Eq,
    False,
    Ge,
    Gt,
    Le,
    Lt,
    Ne,
    Not,
    Or,
    True,
    Xor,
    Copy,
    Dup,
    Exch,
    Index,
    Pop,
    Roll,
}
