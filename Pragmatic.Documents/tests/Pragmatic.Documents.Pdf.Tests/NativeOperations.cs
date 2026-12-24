using System.Runtime.InteropServices;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>Whether the native library the page operations still call loads here, probed the way their P/Invokes resolve it.</summary>
internal static class NativeOperations
{
    public static bool Available { get; } = NativeLibrary.TryLoad(NativePdfImports.LibName, typeof(PdfOperations).Assembly, null, out _);
}
