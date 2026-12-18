namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>One pair an association entity declares with <c>[Associates&lt;TParent, TChild&gt;]</c>.</summary>
/// <param name="ParentName">The name the parent's type is stored under: the type's own.</param>
/// <param name="ParentFullTypeName">The parent, fully qualified with <c>global::</c>.</param>
/// <param name="ChildName">The name the child's type is stored under.</param>
/// <param name="ChildFullTypeName">The child, fully qualified with <c>global::</c>.</param>
/// <param name="OnParentDeleted">The <c>AssociationDelete</c> value deleting the parent applies, as its number.</param>
/// <param name="OnChildDeleted">The <c>AssociationDelete</c> value deleting the child applies, as its number.</param>
internal sealed record AssociationPairModel(
    string ParentName,
    string ParentFullTypeName,
    string ChildName,
    string ChildFullTypeName,
    int OnParentDeleted,
    int OnChildDeleted);
