using Pragmatic.SourceGenerator.Features.Resource.Models;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Resource;

/// <summary>
///     The route parameter a <c>[Resource]</c> names its id by, when <c>ParamName</c> is not given: the singular of the segment, by the same
///     rule the traits hanging under that segment use, so <c>/properties/{propertyId}</c> and <c>/properties/{propertyId}/comments</c> agree.
/// </summary>
/// <remarks>
///     It trimmed every trailing <c>s</c>: <c>properties</c> gave <c>{propertieId}</c>, in the route and in the OpenAPI document, while a
///     trait on the same entity said <c>{propertyId}</c>.
/// </remarks>
public class AResourcesRouteParameterIsTheSingularOfItsSegmentTests
{
    private static ResourceModel Resource(string segment, string? paramName = null) => new()
    {
        Namespace = "Showcase.Catalog.Entities",
        TypeName = "Property",
        FullTypeName = "global::Showcase.Catalog.Entities.Property",
        Segment = segment,
        ParamName = paramName,
        BoundaryFullTypeName = "global::Showcase.Catalog.CatalogBoundary",
        BoundaryName = "Catalog",
        IdType = "System.Guid",
    };

    [Theory]
    [InlineData("properties", "propertyId")]
    [InlineData("room-types", "roomTypeId")]
    [InlineData("guests", "guestId")]
    [InlineData("addresses", "addressId")]
    public void TheParameter_IsTheSingularOfTheSegment(string segment, string expected)
        => Resource(segment).ResolvedParamName.Should().Be(expected);

    /// <summary>The control: a name given is the name used.</summary>
    [Fact]
    public void AGivenName_IsKept()
        => Resource("properties", "hotelId").ResolvedParamName.Should().Be("hotelId");
}
