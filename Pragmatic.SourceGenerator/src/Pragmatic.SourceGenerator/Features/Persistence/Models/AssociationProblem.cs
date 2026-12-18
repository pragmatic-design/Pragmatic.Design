using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>What is wrong with an <c>[Associates&lt;TParent, TChild&gt;]</c> declaration: a diagnostic's id, where, and its message's arguments.</summary>
internal sealed record AssociationProblem(string Id, LocationInfo? Where, EquatableArray<string> Arguments);
