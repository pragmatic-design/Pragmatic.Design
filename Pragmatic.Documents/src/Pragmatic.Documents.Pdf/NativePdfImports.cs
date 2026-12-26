using System.Runtime.InteropServices;

namespace Pragmatic.Documents.Pdf;

/// <summary>
/// P/Invoke surface for the native <c>Pragmatic.Pdf.Native</c> library. Nothing the package does calls it any
/// more: rendering and the page operations are managed. It stays only so the tests can record the native
/// engine's output to compare against, and goes with the native library.
/// </summary>
internal static partial class NativePdfImports
{
    internal const string LibName = "Pragmatic.Pdf.Native";

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    internal static unsafe partial int pragmatic_doc_to_pdf(
        byte* json, nuint json_len,
        nint* out_pdf, nuint* out_pdf_len);

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    internal static partial int pragmatic_last_error(nint buf, nuint buf_len);

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    internal static partial void pragmatic_free_buffer(nint ptr, nuint len);

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    internal static unsafe partial int pragmatic_pdf_merge(
        nint* pdf_ptrs, nuint* pdf_lens, nuint count,
        nint* out_pdf, nuint* out_pdf_len);

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    internal static unsafe partial int pragmatic_pdf_split(
        byte* pdf, nuint pdf_len,
        uint from_page, uint to_page,
        nint* out_pdf, nuint* out_pdf_len);

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    internal static unsafe partial int pragmatic_pdf_page_count(
        byte* pdf, nuint pdf_len, uint* out_count);
}
