namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>A decoded JPEG 2000 image: the size of its area on the reference grid, and its components.</summary>
internal sealed class Jpeg2000Image(int width, int height, Jpeg2000Component[] components)
{
    public int Width => width;
    public int Height => height;
    public IReadOnlyList<Jpeg2000Component> Components => components;
}
