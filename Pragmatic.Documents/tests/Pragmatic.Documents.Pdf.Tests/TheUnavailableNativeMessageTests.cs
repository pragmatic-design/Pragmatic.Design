using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
/// What a caller of merge, split or page count reads when the native library cannot be loaded: the operations that
/// need it, every platform it ships for, and that rendering does not need it. Rendering is managed, so the message no
/// longer sends the caller to <see cref="PdfRenderer.IsSupported" />, which is true everywhere.
/// </summary>
/// <remarks>
///     Built directly: on a machine where the native library loads, an operation never reaches it.
/// </remarks>
public class TheUnavailableNativeMessageTests
{
    [Fact]
    public void NativeUnavailable_NamesTheOperationsThatNeedItAndEveryPlatformThatShips()
    {
        var message = NativePdfImports.NativeUnavailable(new DllNotFoundException()).Message;

        message.Should().Contain("merge, split and page count");
        message.Should().Contain("win-x64").And.Contain("linux-x64");
        message.Should().Contain("Rendering a document does not need it");
        message.Should().NotContain("IsSupported");
    }
}
