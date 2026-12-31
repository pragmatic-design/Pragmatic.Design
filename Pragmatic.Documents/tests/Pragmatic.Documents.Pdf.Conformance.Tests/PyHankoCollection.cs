using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     The test classes that run pyHanko share one container: each class with its own fixture would build the same image at
///     the same time, and the two builds collide on the image archive Testcontainers writes.
/// </summary>
[CollectionDefinition(Name)]
public sealed class PyHankoCollection : ICollectionFixture<PyHankoFixture>
{
    public const string Name = "pyHanko";
}
