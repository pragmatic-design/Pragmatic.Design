namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     A test of merge, split or page count, which still go through the native library until they move onto the
///     managed reader and writer (#851): skipped where the library is not shipped. Rendering is managed and needs
///     no such guard.
/// </summary>
public sealed class NativeOperationsFact : FactAttribute
{
    public NativeOperationsFact()
    {
        if (!NativeOperations.Available)
            Skip = "The native PDF library (pragmatic_pdf) is not available on this platform.";
    }
}
