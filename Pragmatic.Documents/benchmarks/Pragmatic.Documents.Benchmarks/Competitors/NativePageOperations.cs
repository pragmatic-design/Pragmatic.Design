using System.Runtime.InteropServices;

namespace Pragmatic.Documents.Benchmarks.Competitors;

/// <summary>
///     The native library's page operations, called as <c>PdfOperations</c> called them before they became
///     managed (#851): the row the managed ones are measured against, until the native library goes.
/// </summary>
internal static unsafe partial class NativePageOperations
{
    private const string LibName = "Pragmatic.Pdf.Native";

    public static uint PageCount(byte[] pdf)
    {
        uint count;
        fixed (byte* bytes = pdf)
            Check(pragmatic_pdf_page_count(bytes, (nuint)pdf.Length, &count));
        return count;
    }

    public static byte[] Split(byte[] pdf, uint fromPage, uint toPage)
    {
        nint output;
        nuint length;
        fixed (byte* bytes = pdf)
            Check(pragmatic_pdf_split(bytes, (nuint)pdf.Length, fromPage, toPage, &output, &length));
        return Take(output, length);
    }

    public static byte[] Merge(byte[][] pdfs)
    {
        var handles = new GCHandle[pdfs.Length];
        var pointers = stackalloc nint[pdfs.Length];
        var lengths = stackalloc nuint[pdfs.Length];
        try
        {
            for (var i = 0; i < pdfs.Length; i++)
            {
                handles[i] = GCHandle.Alloc(pdfs[i], GCHandleType.Pinned);
                pointers[i] = handles[i].AddrOfPinnedObject();
                lengths[i] = (nuint)pdfs[i].Length;
            }

            nint output;
            nuint length;
            Check(pragmatic_pdf_merge(pointers, lengths, (nuint)pdfs.Length, &output, &length));
            return Take(output, length);
        }
        finally
        {
            foreach (var handle in handles)
            {
                if (handle.IsAllocated)
                    handle.Free();
            }
        }
    }

    private static byte[] Take(nint buffer, nuint length)
    {
        try
        {
            var result = new byte[checked((int)length)];
            Marshal.Copy(buffer, result, 0, result.Length);
            return result;
        }
        finally
        {
            pragmatic_free_buffer(buffer, length);
        }
    }

    private static void Check(int code)
    {
        if (code < 0)
            throw new InvalidOperationException($"The native page operation failed with code {code}.");
    }

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void pragmatic_free_buffer(nint ptr, nuint len);

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial int pragmatic_pdf_merge(nint* pdfPtrs, nuint* pdfLens, nuint count, nint* outPdf, nuint* outPdfLen);

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial int pragmatic_pdf_split(byte* pdf, nuint pdfLen, uint fromPage, uint toPage, nint* outPdf, nuint* outPdfLen);

    [LibraryImport(LibName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial int pragmatic_pdf_page_count(byte* pdf, nuint pdfLen, uint* outCount);
}
