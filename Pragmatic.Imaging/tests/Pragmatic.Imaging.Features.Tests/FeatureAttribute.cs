namespace Pragmatic.Imaging.Features.Tests;

/// <summary>
///     The cell of the feature matrix a test proves: its area (a table of the page) and its row, for the library its class
///     names with <see cref="FeatureLibraryAttribute" />. A test is a ✓ when it shows the library does the thing, checked
///     by an oracle; with <see cref="Refused" /> it is a ✗, and it shows the library refuses it.
/// </summary>
/// <remarks>
///     <c>scripts/imaging-feature-matrix.mjs</c> reads these attributes from the source, so each is written on one line,
///     with string literals.
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class FeatureAttribute(string area, string row) : Attribute
{
    public string Area { get; } = area;

    public string Row { get; } = row;

    /// <summary>The test shows the library refuses the feature, rather than doing it.</summary>
    public bool Refused { get; init; }
}
