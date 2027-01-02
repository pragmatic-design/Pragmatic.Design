namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Tests that hold each input to a time run alone: another class drawing pages at the same moment takes the cores and
///     fills the heap whose collection pauses every thread, and the time then measures the neighbours rather than the input.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimedRenderingCollection
{
    public const string Name = "timed rendering";
}
