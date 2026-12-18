using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>A member marked <c>[AuditHistory]</c> that the history records nothing of: where, and its message's arguments.</summary>
internal sealed record AuditHistoryProblem(LocationInfo? Where, EquatableArray<string> Arguments);
