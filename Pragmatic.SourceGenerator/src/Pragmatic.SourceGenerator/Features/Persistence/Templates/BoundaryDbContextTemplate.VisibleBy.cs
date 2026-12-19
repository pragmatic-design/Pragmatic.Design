using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

/// <summary>
///     The <c>[VisibleBy&lt;TDimension&gt;]</c> filters: one named EF Core query filter per dimension of an entity, reading the caller through
///     the scoped <c>CallerVisibility</c> the context is handed.
/// </summary>
/// <remarks>
///     <para>
///         The filters read the caller through properties of the context, not through calls in the lambda: EF Core evaluates a context member
///         per query and binds it as a parameter, which is what makes a filter on a cached model answer each caller with their own ids. The
///         ids become one array parameter, compared with the column, so an index on the column serves the query.
///     </para>
///     <para>
///         A model filter, not an <c>IQueryFilter</c>, because it reaches everything a query of the entity touches: an <c>Include</c>, a
///         projected collection, a count, a raw <c>Set&lt;T&gt;()</c>, and the load an update or a delete goes through.
///     </para>
/// </remarks>
internal sealed partial class BoundaryDbContextTemplate
{
    private const string CallerVisibilityType = "global::Pragmatic.Persistence.Visibility.CallerVisibility";

    private IEnumerable<DbContextEntityModel> VisibleByEntities()
        => _model.Entities.Concat(_model.ReadAccessEntities)
            .Where(e => e.VisibleBy.Length > 0 && e.VisibleByBypassPermission is not null)
            .GroupBy(e => e.FullTypeName)
            .Select(g => g.First());

    /// <summary>The context properties the filters read: whether each entity's rule is lifted or closed, and the caller's ids per dimension.</summary>
    private void RenderCallerVisibilityMembers()
    {
        if (!_model.RequiresCallerVisibility)
            return;

        foreach (var entity in VisibleByEntities())
        {
            var id = Identifier(entity.FullTypeName);
            AppendLine();
            XmlSummary($"Whether the caller sees every {entity.TypeName}: they hold its view-all permission, or the filters are lifted.");
            AppendLine($"private bool __VisibleByLifted_{id} => _callerVisibility != null && _callerVisibility.Lifts(typeof({entity.FullTypeName}), \"{entity.VisibleByBypassPermission}\");");
            AppendLine();
            XmlSummary($"Whether the caller sees no {entity.TypeName}: no one is authenticated and the filters fail closed, or no caller was handed in.");
            AppendLine($"private bool __VisibleByClosed_{id} => _callerVisibility == null || _callerVisibility.Closes(typeof({entity.FullTypeName}), \"{entity.VisibleByBypassPermission}\");");
        }

        var dimensions = VisibleByEntities().SelectMany(e => e.VisibleBy.AsImmutableArray())
            .GroupBy(d => d.Dimension)
            .Select(g => g.First());
        foreach (var dimension in dimensions)
        {
            AppendLine();
            XmlSummary($"The caller's ids of {dimension.Dimension}; empty without a caller.");
            AppendLine($"private {dimension.Key}[] __VisibleBy_{Identifier(dimension.Dimension)} => _callerVisibility?.Of<{dimension.Dimension}, {dimension.Key}>() ?? [];");
        }
    }

    private void RenderVisibleByQueryFilters()
    {
        var entities = VisibleByEntities().ToList();
        if (entities.Count == 0)
            return;

        AppendLine();
        Comment("[VisibleBy]: a row is the caller's when its value of each dimension is one of theirs, or empty. One named filter per dimension.");
        foreach (var entity in entities)
        {
            var id = Identifier(entity.FullTypeName);
            foreach (var dimension in entity.VisibleBy.AsImmutableArray())
            {
                var ids = $"__VisibleBy_{Identifier(dimension.Dimension)}";
                var match = dimension.IsNullable
                    ? $"e.{dimension.Property} == null || {ids}.Contains(e.{dimension.Property}.Value)"
                    : $"{ids}.Contains(e.{dimension.Property})";
                AppendLine(
                    $"modelBuilder.Entity<{entity.FullTypeName}>().HasQueryFilter(\"{dimension.FilterName}\", " +
                    $"e => __VisibleByLifted_{id} || (!__VisibleByClosed_{id} && ({match})));");
            }
        }
    }

    private static string Identifier(string fullName)
    {
        var name = fullName.StartsWith("global::", StringComparison.Ordinal) ? fullName.Substring(8) : fullName;
        return name.Replace('.', '_');
    }
}
