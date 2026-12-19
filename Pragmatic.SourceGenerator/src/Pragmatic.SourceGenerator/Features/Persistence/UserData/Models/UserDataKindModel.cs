namespace Pragmatic.SourceGenerator.Features.Persistence.UserData.Models;

/// <summary>A payload type with <c>[UserData("kind")]</c>, registered as that kind's when its assembly loads.</summary>
/// <param name="FullyQualifiedName">The type, with <c>global::</c>.</param>
/// <param name="Kind">The kind; empty when the attribute names none, which registers nothing.</param>
internal sealed record UserDataKindModel(string FullyQualifiedName, string Kind);
