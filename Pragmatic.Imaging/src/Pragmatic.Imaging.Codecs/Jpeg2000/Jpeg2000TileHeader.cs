namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     What the codestream says of one tile once its tile-parts are read: its COD, the coding style, quantization and
///     region-of-interest shift of each component, its progressions, its packet data with the tile-parts joined, and its
///     packet headers when PPM or PPT markers carry them apart from the data.
/// </summary>
internal sealed record Jpeg2000TileHeader(int Index, Jpeg2000Cod Cod, Jpeg2000CodingStyle[] Styles, Jpeg2000Quantization[] Quantizations,
    int[] RoiShifts, Jpeg2000ProgressionChange[] Progressions, ReadOnlyMemory<byte> Data, ReadOnlyMemory<byte>? PackedHeaders)
{
    /// <summary>Whether the colour transform applies: the COD asks for it and there are three components to transform.</summary>
    public bool MultipleComponentTransform => Cod.Mct != 0 && Styles.Length >= 3;
}
