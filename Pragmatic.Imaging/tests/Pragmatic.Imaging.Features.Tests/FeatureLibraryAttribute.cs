namespace Pragmatic.Imaging.Features.Tests;

/// <summary>The column of the feature matrix every <see cref="FeatureAttribute" /> test of the class fills.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class FeatureLibraryAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
