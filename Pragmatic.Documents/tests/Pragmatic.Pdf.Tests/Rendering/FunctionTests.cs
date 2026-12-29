using System.Text;
using Pragmatic.Pdf.Rendering.Functions;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     The four kinds of function of ISO 32000-1 §7.10, each evaluated at points whose value the clause fixes, worked out by
///     hand from its formulas.
/// </summary>
public class FunctionTests
{
    [Fact]
    public void An_exponential_function_interpolates_between_its_ends_by_a_power_of_the_input()
    {
        var function = new ExponentialFunction([0, 1], null, [0, 1, 0.5f], [1, 0, 0.5f], 2);

        AssertOutputs(function, [0.5f], 0.25f, 0.75f, 0.5f);
        AssertOutputs(function, [1], 1, 0, 0.5f);
        // An input outside the domain is clipped to it first.
        AssertOutputs(function, [3], 1, 0, 0.5f);
    }

    [Fact]
    public void An_exponential_function_clips_its_outputs_to_its_range()
    {
        var function = new ExponentialFunction([0, 1], [0, 0.6f], [0], [1], 1);

        AssertOutputs(function, [0.9f], 0.6f);
    }

    [Fact]
    public void A_stitching_function_maps_each_piece_of_its_domain_onto_its_function()
    {
        var rising = new ExponentialFunction([0, 1], null, [0], [1], 1);
        var falling = new ExponentialFunction([0, 1], null, [1], [0], 1);
        var function = new StitchingFunction([0, 1], null, [rising, falling], [0.5f], [0, 1, 0, 1]);

        AssertOutputs(function, [0.25f], 0.5f);
        // A point on a bound belongs to the piece after it.
        AssertOutputs(function, [0.5f], 1);
        AssertOutputs(function, [0.75f], 0.5f);
    }

    [Fact]
    public void A_stitching_function_can_run_a_piece_backwards_through_its_encode()
    {
        var rising = new ExponentialFunction([0, 1], null, [0], [1], 1);
        var function = new StitchingFunction([0, 2], null, [rising], [], [1, 0]);

        AssertOutputs(function, [0.5f], 0.75f);
    }

    [Fact]
    public void A_sampled_function_interpolates_linearly_between_its_samples()
    {
        // Two inputs, a 2 × 2 grid, one output in 8 bits: 0 and 255 on the first row, 255 and 0 on the second.
        var function = new SampledFunction([0, 1, 0, 1], [0, 1], [2, 2], [0, 1, 0, 1], [0, 1], [0, 255, 255, 0], 8);

        AssertOutputs(function, [0, 0], 0);
        AssertOutputs(function, [1, 0], 1);
        AssertOutputs(function, [0.5f, 0.5f], 0.5f);
        AssertOutputs(function, [0.25f, 0], 0.25f);
    }

    [Fact]
    public void A_sampled_function_maps_its_samples_through_its_decode()
    {
        var function = new SampledFunction([0, 1], [0, 1], [2], [0, 1], [1, 0], [0, 15], 4);

        AssertOutputs(function, [0], 1);
        AssertOutputs(function, [1], 0);
    }

    [Theory]
    [InlineData("{ 2 copy add 2 div }", new[] { 0.2f, 0.6f }, new[] { 0.2f, 0.6f, 0.4f })]
    [InlineData("{ 0.5 gt { 1 } { 0 } ifelse }", new[] { 0.7f }, new[] { 1f })]
    [InlineData("{ 0.5 gt { 1 } { 0 } ifelse }", new[] { 0.3f }, new[] { 0f })]
    [InlineData("{ 90 mul sin }", new[] { 1f }, new[] { 1f })]
    [InlineData("{ dup 0.5 lt { pop 0.25 } if }", new[] { 0.1f }, new[] { 0.25f })]
    [InlineData("{ 3 1 roll exch }", new[] { 0.1f, 0.2f, 0.3f }, new[] { 0.3f, 0.2f, 0.1f })]
    [InlineData("{ 4 mul cvi 2 idiv 4 div }", new[] { 0.9f }, new[] { 0.25f })]
    public void A_PostScript_calculator_function_runs_its_program_on_the_stack(string program, float[] input, float[] expected)
    {
        var code = PostScriptCompiler.Compile(Encoding.ASCII.GetBytes(program));
        Assert.NotNull(code);
        var domain = Enumerable.Repeat(new[] { 0f, 1f }, input.Length).SelectMany(p => p).ToArray();
        var range = Enumerable.Repeat(new[] { 0f, 1f }, expected.Length).SelectMany(p => p).ToArray();

        AssertOutputs(new PostScriptFunction(domain, range, code), input, expected);
    }

    [Theory]
    [InlineData("{ pop pop }")]
    [InlineData("{ 1 0 div }")]
    public void A_PostScript_program_that_fails_gives_zero_outputs_and_does_not_throw(string program)
    {
        var code = PostScriptCompiler.Compile(Encoding.ASCII.GetBytes(program));
        Assert.NotNull(code);

        AssertOutputs(new PostScriptFunction([0, 1], [0, 1], code), [0.5f], 0);
    }

    [Theory]
    [InlineData("{ 1 ")]
    [InlineData("1 2 add")]
    [InlineData("{ 1 if }")]
    public void A_PostScript_program_that_does_not_parse_is_refused(string program) =>
        Assert.Null(PostScriptCompiler.Compile(Encoding.ASCII.GetBytes(program)));

    private static void AssertOutputs(PdfFunction function, float[] input, params float[] expected)
    {
        var output = new float[PdfFunction.MaxArity];
        function.Evaluate(input, output);
        for (var i = 0; i < expected.Length; i++)
            Assert.True(Math.Abs(output[i] - expected[i]) < 1e-4, $"Output {i} is {output[i]}, expected {expected[i]}.");
    }
}
