namespace Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

/// <summary>The scenes of the drawing comparison, each on a white canvas of <see cref="SceneSet.Size" /> pixels square.</summary>
public enum DrawingScene
{
    /// <summary>A star, an ellipse, an even-odd ring and a translucent shape of cubics and an arc, filled.</summary>
    Shapes,

    /// <summary>Nine zigzags 14 px wide, one for each join and cap.</summary>
    Strokes,

    /// <summary>A dashed ellipse with round caps and a dashed cubic with butt caps.</summary>
    Dashes,

    /// <summary>Sixteen stripes through an ellipse and a star, two clips nested.</summary>
    Clip,

    /// <summary>A linear gradient of three stops on a rectangle and a radial one on an ellipse.</summary>
    Gradients,

    /// <summary>A bold heading and four lines of text in Noto Sans.</summary>
    Text,
}
