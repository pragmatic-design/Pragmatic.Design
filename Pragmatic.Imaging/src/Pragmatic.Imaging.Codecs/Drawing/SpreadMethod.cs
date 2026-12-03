namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>What a gradient shows beyond its start and its end.</summary>
public enum SpreadMethod
{
    /// <summary>The first and last colours carry on.</summary>
    Pad,

    /// <summary>The gradient starts again from its start.</summary>
    Repeat,

    /// <summary>The gradient runs back and forth.</summary>
    Reflect,
}
