using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.Query.Adapters;
using Pragmatic.Persistence.Query.Results;
using Showcase.Catalog.Infrastructure.Grids;

namespace Showcase.Catalog.Properties.Endpoints;

/// <summary>
///     The grid's page with the property's custom fields (#1135): <c>customFields.&lt;id&gt;</c> filters and sorts on a field the caller may
///     read, and each row answers only the fields they may read. A part of its own because the documents variant leaves custom fields out
///     (PRAG3115) and links its own <c>LoadPageAsync</c>.
/// </summary>
public partial class DevExpressSearchPropertiesEndpoint
{
    private IServiceProvider _services = null!;

    private ICurrentUser _caller = null!;

    private partial async Task<Result<PagedResult<PropertySummaryDto>>> LoadPageAsync(DevExpressLoadOptions options, CancellationToken ct)
    {
        var fields = await CustomFieldSources.ColumnsAsync(typeof(Property), _services, _caller, ct).ConfigureAwait(false);
        var page = await ThePropertyGrid.LoadAsync(_properties, options, fields, ct).ConfigureAwait(false);
        List<PropertySummaryDto> rows = [.. page.Items.Select(PropertySummaryDto.Selector)];
        await CustomFieldSources.KeepReadableAsync(typeof(Property), rows, static r => r.CustomFields, static (r, values) => r.CustomFields = values,
            _services, _caller, ct).ConfigureAwait(false);
        return PagedResult<PropertySummaryDto>.Success(rows, page.TotalCount, page.Page, page.PageSize);
    }
}
