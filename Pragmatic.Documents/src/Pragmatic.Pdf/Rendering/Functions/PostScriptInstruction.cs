namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>One step of a compiled calculator program: an operator, the number a push pushes, the index a jump goes to.</summary>
internal readonly record struct PostScriptInstruction(PostScriptOperator Operator, double Value = 0, int Target = 0);
