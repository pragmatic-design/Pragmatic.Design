using System.Diagnostics;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     Bytes that are no format the managed core reads are refused as a decode failure, by the header check and by the decode
///     alike, and nothing is loaded to try them: there is no second engine to hand them to.
/// </summary>
public sealed class AFileTheCoreDoesNotRecognizeIsRefusedTests
{
    private static readonly byte[] NotAnImage = "%PDF-1.7 not an image, whatever else it is"u8.ToArray();

    [Fact]
    public void Identify_refuses_it_as_a_decode_failure_with_no_native_library_loaded()
    {
        var refusal = Assert.Throws<ImagingException>(() => ImageInfo.FromBytes(NotAnImage));

        refusal.Reason.Should().Be(ImagingError.DecodeFailed);
        NativeImagingModules().Should().BeEmpty();
    }

    [Fact]
    public void Load_refuses_it_as_a_decode_failure_with_no_native_library_loaded()
    {
        var refusal = Assert.Throws<ImagingException>(() => ImagePipeline.Load(NotAnImage).Dispose());

        refusal.Reason.Should().Be(ImagingError.DecodeFailed);
        NativeImagingModules().Should().BeEmpty();
    }

    // The names the native library had on each platform, as built and as packed.
    private static List<string> NativeImagingModules()
    {
        using var process = Process.GetCurrentProcess();
        return process.Modules.Cast<ProcessModule>()
            .Select(module => module.ModuleName)
            .Where(name => name.Contains("Pragmatic.Imaging.Native", StringComparison.OrdinalIgnoreCase)
                || name.Contains("pragmatic_imaging_native", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
