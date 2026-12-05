namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>One reference of an <c>iref</c> box: an item that refers to others, and how (<c>auxl</c>, <c>cdsc</c>, <c>dimg</c>, <c>thmb</c>).</summary>
/// <param name="Type">The reference type, its four characters.</param>
/// <param name="From">The item that refers.</param>
/// <param name="To">The items it refers to.</param>
internal sealed record AvifReference(string Type, uint From, uint[] To);
