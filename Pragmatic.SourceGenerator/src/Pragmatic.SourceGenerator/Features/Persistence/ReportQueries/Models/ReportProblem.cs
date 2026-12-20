using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;

/// <summary>A <c>[Reportable]</c> the catalog cannot write, and why: reported as PRAG0768 where it was declared.</summary>
internal sealed record ReportProblem(string Member, string Reason, LocationInfo? Location);
