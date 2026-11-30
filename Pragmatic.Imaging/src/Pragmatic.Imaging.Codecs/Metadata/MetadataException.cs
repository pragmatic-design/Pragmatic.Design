namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     A metadata block refused because it is hostile or past the limits: too large, too many directories or entries, or
///     a directory loop. A block that is merely damaged (an offset past the end) is read as far as it can be instead.
/// </summary>
public sealed class MetadataException(string message, MetadataError reason) : Exception(message)
{
    public MetadataError Reason { get; } = reason;
}
