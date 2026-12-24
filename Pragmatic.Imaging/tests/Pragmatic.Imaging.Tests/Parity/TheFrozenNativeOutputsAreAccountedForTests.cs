using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Tests.Parity;

/// <summary>
///     The native library's outputs the parity tests and the AVIF benchmarks read, kept when the library was
///     removed (#991): every file is listed with what produced it, since nothing in the repository can
///     produce it again.
/// </summary>
public sealed class TheFrozenNativeOutputsAreAccountedForTests
{
    [Fact]
    public void TheRecordings_AreEachListedWithTheirProvenance() => ReferenceManifest.AssertComplete(FrozenNativeStore.Directory);

    [Fact]
    public void TheAvifFiles_AreEachListedWithTheirProvenance() =>
        ReferenceManifest.AssertComplete(Path.Combine(AppContext.BaseDirectory, "References", "Avif"));
}
