using Pragmatic.Persistence.Query.Adapters;
using Pragmatic.Persistence.Query.Results;
using Showcase.Catalog.Infrastructure.Grids;

namespace Showcase.Catalog.Properties.Endpoints;

/// <summary>The grid's page on the documents engine, where a property has no custom fields (PRAG3115): the page as the adapter reads it.</summary>
public partial class DevExpressSearchPropertiesEndpoint
{
    private partial async Task<Result<PagedResult<PropertySummaryDto>>> LoadPageAsync(DevExpressLoadOptions options, CancellationToken ct)
    {
        var page = await ThePropertyGrid.LoadAsync(_properties, options, ct).ConfigureAwait(false);
        return PagedResult<PropertySummaryDto>.Success([.. page.Items.Select(PropertySummaryDto.Selector)], page.TotalCount, page.Page, page.PageSize);
    }
}
