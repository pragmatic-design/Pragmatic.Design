using System.Collections.Immutable;
using System.Linq;
using Pragmatic.SourceGenerator.Features.Resource.Models;
using Pragmatic.SourceGenerator.Features.Resource.Transforms;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Resource;

/// <summary>
///     A <c>[Resource]</c> whose capabilities have a write that answers with the read shape, and not Read itself, still gets that shape's
///     mapping: the write's endpoint calls its <c>FromEntity</c>.
/// </summary>
/// <remarks>
///     The read DTO was written whenever something answered with it, and its mapping only when Read was among the capabilities. A resource
///     declared with Restore alone compiled to an endpoint calling a <c>FromEntity</c> nobody wrote (CS0117), and the Showcase's room types
///     carried Read to get round it.
/// </remarks>
public class AWriteAnswersWithTheReadShapeWithoutReadTests
{
    private const int Read = 2;
    private const int Delete = 8;
    private const int Search = 32;
    private const int Restore = 64;

    private static ResourceCrudModel Model(int capabilities, bool softDelete = true) => new()
    {
        Resource = new ResourceModel
        {
            Namespace = "Showcase.Booking.Entities",
            TypeName = "Template",
            FullTypeName = "global::Showcase.Booking.Entities.Template",
            Segment = "templates",
            Capabilities = capabilities,
            BoundaryFullTypeName = "global::Showcase.Booking.BookingBoundary",
            BoundaryName = "Booking",
            IdType = "System.Guid",
        },
        IsSoftDelete = softDelete,
        Properties = ImmutableArray.Create(
            new ResourcePropertyInfo { Name = "Id", TypeName = "Guid", IsPrimaryKey = true },
            new ResourcePropertyInfo { Name = "Name", TypeName = "string", IsRequired = true }),
    };

    [Theory]
    [InlineData(Restore)]
    [InlineData(Delete | Restore)]
    public void ASoftWriteWithoutRead_MapsTheReadShape(int capabilities)
        => ResourceMappingModelBuilder.Build(Model(capabilities)).Select(m => m.TypeName).Should().Contain("TemplateReadDto");

    /// <summary>The control: with Read in the set, as before.</summary>
    [Fact]
    public void WithRead_MapsTheReadShape()
        => ResourceMappingModelBuilder.Build(Model(Read)).Select(m => m.TypeName).Should().Contain("TemplateReadDto");

    /// <summary>The list shape, by the same rule: a search answers with it, with List in the set or not.</summary>
    [Fact]
    public void ASearchWithoutList_MapsTheListShape()
        => ResourceMappingModelBuilder.Build(Model(Search)).Select(m => m.TypeName).Should().Contain("TemplateListItemDto");

    /// <summary>A hard delete answers with nothing, so nothing answers with the read shape and nothing maps it.</summary>
    [Fact]
    public void AHardDeleteAlone_MapsNothing()
        => ResourceMappingModelBuilder.Build(Model(Delete, softDelete: false)).Should().BeEmpty();
}
