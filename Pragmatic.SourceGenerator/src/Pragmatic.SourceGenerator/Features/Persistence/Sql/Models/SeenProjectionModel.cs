using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>
///     The projection of a <c>Select</c> written on an <c>IQueryable&lt;T&gt;</c> of an entity, as the runtime path reads it: the columns, the
///     navigations' joins and the row constructor the compile-time translation wrote, held once per result type in <see cref="TypeName" />&lt;TElement&gt;.
///     <see cref="Construct" /> builds a <c>TElement</c> from the reader <c>r</c> and the dialect <c>d</c>.
/// </summary>
internal sealed record SeenProjectionModel(string TypeName, string EntityType, EquatableArray<string> Columns, EquatableArray<string> Joins, string Construct);
