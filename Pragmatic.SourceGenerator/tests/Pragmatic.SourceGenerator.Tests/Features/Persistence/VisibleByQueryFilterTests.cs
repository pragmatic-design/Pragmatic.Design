using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Templates;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>[VisibleBy&lt;TDimension&gt;]</c> on EF Core (#1143): the boundary's DbContext takes the caller's visibility and installs one named
///     query filter per dimension, whose values are the context's properties, so EF Core parameterizes them per query. What the filters select is
///     proved by the Showcase's host tests (<c>RowVisibilityByTheCallerTests</c>); this pins the shape the template writes.
/// </summary>
public class VisibleByQueryFilterTests
{
    private const string Entity = "MyApp.Field.Entities.Inspection";

    private static string Render(params VisibleByModel[] dimensions) => new BoundaryDbContextTemplate(new BoundaryDbContextModel
    {
        Namespace = "MyApp.Field.Entities",
        ClassName = "FieldDbContext",
        BoundaryName = "Field",
        BoundaryTypeName = "MyApp.Field.FieldBoundary",
        EfCoreProvider = EfCoreProvider.PostgreSql,
        Entities = new[]
        {
            new DbContextEntityModel
            {
                FullTypeName = Entity,
                TypeName = "Inspection",
                DbSetName = "Inspections",
                ConfigurationTypeName = "InspectionEntityConfig",
                VisibleBy = dimensions.ToEquatableArray(),
                VisibleByBypassPermission = dimensions.Length > 0 ? "field.inspection.view-all" : null,
            },
        }.ToEquatableArray(),
    }).RenderOutput().Text;

    [Fact]
    public void ANullableDimension_IsANamedFilter_WhereNoValueIsEveryones()
    {
        var source = Render(new VisibleByModel("global::MyApp.Site", "global::System.Guid", "SiteId", IsNullable: true));

        source.Should().Contain("global::Pragmatic.Persistence.Visibility.CallerVisibility? callerVisibility = null",
            "the context takes the caller's visibility, optional as the tenant's context is");
        source.Should().Contain($"modelBuilder.Entity<{Entity}>().HasQueryFilter(\"VisibleBy:MyApp.Site\"",
            "one named filter per dimension, which a caller can name to lift");
        source.Should().Contain("e.SiteId == null || __VisibleBy_MyApp_Site.Contains(e.SiteId.Value)",
            "a row with no site is everyone's; otherwise its site is among the caller's");
        source.Should().Contain($"_callerVisibility.Lifts(typeof({Entity}), \"field.inspection.view-all\")",
            "the entity's view-all lifts the rule, and so does a caller who disabled the entity's filters");
    }

    [Fact]
    public void ADimensionThatIsAlwaysSet_HasNoNullBranch()
    {
        var source = Render(new VisibleByModel("global::MyApp.Team", "global::System.Int32", "TeamId", IsNullable: false));

        source.Should().Contain("__VisibleBy_MyApp_Team.Contains(e.TeamId)");
        source.Should().NotContain("e.TeamId == null");
    }

    /// <summary>The control: an entity with no dimension gets neither the parameter nor a filter.</summary>
    [Fact]
    public void AnEntityWithNoDimension_GetsNoCallerVisibility()
    {
        var source = Render();

        source.Should().NotContain("CallerVisibility");
        source.Should().NotContain("VisibleBy:");
    }
}
