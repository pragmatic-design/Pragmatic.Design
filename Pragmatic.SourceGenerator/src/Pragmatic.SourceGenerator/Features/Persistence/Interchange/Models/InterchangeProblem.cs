using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

/// <summary>A declaration an export or an import cannot be generated from: where, and its message's arguments.</summary>
internal sealed record InterchangeProblem(LocationInfo? Where, EquatableArray<string> Arguments);
