using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>
///     A specification's predicate compiled where it is written: its field in <c>CompiledPredicates</c>, its text per dialect, its values' kinds.
///     With <paramref name="OrderKey" /> the field is an ordering's key computed from the row (<c>SqlOrderKey</c>), compiled the same way.
/// </summary>
internal sealed record CompiledPredicateModel(string Field, string Sqlite, string PostgreSql, string SqlServer, string MySql, string Oracle, EquatableArray<string> Kinds, bool OrderKey = false);
