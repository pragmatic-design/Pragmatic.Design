using System.Text.Json.Serialization;

namespace Pragmatic.Pdf.Comparison.Benchmarks;

/// <summary>The page texts PdfPig's child process hands back, serialised without reflection.</summary>
[JsonSerializable(typeof(List<string>))]
internal sealed partial class TextJson : JsonSerializerContext;
