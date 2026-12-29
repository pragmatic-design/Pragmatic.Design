namespace Pragmatic.Imaging.Codecs.Arithmetic;

/// <summary>
///     The MQ arithmetic decoder of JBIG2 (ITU-T T.88, Annex E) and JPEG 2000 (ITU-T T.800, Annex C), for the callers that
///     hand one decoder from procedure to procedure: <see cref="MqState" /> behind a reference. A context starts at the
///     state its coding names (0 in JBIG2; 0, 3, 4 or 46 in JPEG 2000) and is updated in place.
/// </summary>
internal sealed class MqDecoder(ReadOnlyMemory<byte> data)
{
    private MqState _state = new(data);

    /// <summary>DECODE (T.88 Figure E.15): the next symbol, 0 or 1, in <paramref name="context" />, which it updates.</summary>
    public int Decode(ref byte context) => _state.Decode(ref context);
}
