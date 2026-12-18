using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

/// <summary>A diagnostic the reader found, reported by the output step: the descriptor by its id, and its two arguments.</summary>
/// <param name="Id">The descriptor's id (<c>PRAG0752</c>).</param>
/// <param name="Subject">The entity, the message's first argument.</param>
/// <param name="Detail">The message's second argument: the token, the member, the parser's reason.</param>
/// <param name="Where">The attribute that declares it; not part of equality.</param>
internal sealed record DisplayNameProblem(string Id, string Subject, string Detail, LocationInfo? Where);
