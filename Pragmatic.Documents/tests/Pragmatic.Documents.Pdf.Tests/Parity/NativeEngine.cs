using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>
///     The native Typst engine, called as <c>PdfRenderer</c> called it before the renderer became managed: the
///     model's JSON with the resources as base64. It records the reference set (<see cref="TheNativeReferencesAreForTheseDocumentsTests" />)
///     and the native page operations' results (<see cref="TheManagedPageOperationsMatchTheNativeOnesTests" />), and goes with the native library.
/// </summary>
internal static class NativeEngine
{
    public static byte[] Render(DocumentModel model, PdfResources? resources)
    {
        var json = Encoding.UTF8.GetBytes(Payload(model, resources));
        unsafe
        {
            nint pdf;
            nuint length;
            fixed (byte* bytes = json)
            {
                if (NativePdfImports.pragmatic_doc_to_pdf(bytes, (nuint)json.Length, &pdf, &length) < 0)
                    throw new InvalidOperationException("The native engine refused the document: " + LastError());
            }

            try
            {
                var result = new byte[checked((int)length)];
                Marshal.Copy(pdf, result, 0, result.Length);
                return result;
            }
            finally
            {
                NativePdfImports.pragmatic_free_buffer(pdf, length);
            }
        }
    }

    public static uint PageCount(byte[] pdf)
    {
        unsafe
        {
            uint count;
            fixed (byte* bytes = pdf)
            {
                if (NativePdfImports.pragmatic_pdf_page_count(bytes, (nuint)pdf.Length, &count) < 0)
                    throw new InvalidOperationException("The native engine could not count the pages: " + LastError());
            }

            return count;
        }
    }

    public static byte[] Split(byte[] pdf, uint fromPage, uint toPage)
    {
        unsafe
        {
            nint output;
            nuint length;
            fixed (byte* bytes = pdf)
            {
                if (NativePdfImports.pragmatic_pdf_split(bytes, (nuint)pdf.Length, fromPage, toPage, &output, &length) < 0)
                    throw new InvalidOperationException("The native engine could not split the file: " + LastError());
            }

            return Take(output, length);
        }
    }

    public static byte[] Merge(IReadOnlyList<byte[]> pdfs)
    {
        var handles = new GCHandle[pdfs.Count];
        try
        {
            var pointers = new nint[pdfs.Count];
            var lengths = new nuint[pdfs.Count];
            for (var i = 0; i < pdfs.Count; i++)
            {
                handles[i] = GCHandle.Alloc(pdfs[i], GCHandleType.Pinned);
                pointers[i] = handles[i].AddrOfPinnedObject();
                lengths[i] = (nuint)pdfs[i].Length;
            }

            unsafe
            {
                nint output;
                nuint length;
                fixed (nint* p = pointers)
                fixed (nuint* l = lengths)
                {
                    if (NativePdfImports.pragmatic_pdf_merge(p, l, (nuint)pdfs.Count, &output, &length) < 0)
                        throw new InvalidOperationException("The native engine could not merge the files: " + LastError());
                }

                return Take(output, length);
            }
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
            NativePdfImports.pragmatic_free_buffer(buffer, length);
        }
    }

    private static string Payload(DocumentModel model, PdfResources? resources)
    {
        var json = DocumentSerializer.Serialize(model);
        if (resources is null || resources.Count == 0)
            return json;

        using var document = JsonDocument.Parse(json);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var property in document.RootElement.EnumerateObject())
                property.WriteTo(writer);
            writer.WriteStartObject("resources");
            foreach (var (name, bytes) in resources)
                writer.WriteString(name, Convert.ToBase64String(bytes));
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string LastError()
    {
        var buffer = Marshal.AllocHGlobal(4096);
        try
        {
            return NativePdfImports.pragmatic_last_error(buffer, 4096) > 0 ? Marshal.PtrToStringUTF8(buffer) ?? "" : "(no message)";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
