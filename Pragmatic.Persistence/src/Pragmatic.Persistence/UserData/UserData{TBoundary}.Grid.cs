using System.Text.Json;
using Pragmatic.Persistence.Query.Adapters;
using Pragmatic.Result;
using Pragmatic.Result.Http;

namespace Pragmatic.Persistence.UserData;

/// <summary>A grid request that names a saved layout.</summary>
public sealed partial class UserData<TBoundary>
{
    /// <summary>
    ///     <paramref name="options" /> with the saved layout it names (<see cref="DevExpressLoadOptions.Layout" />) applied
    ///     (<see cref="GridLayouts.Apply" />), or as they are when they name none. A layout the caller cannot see is not found; a document of
    ///     another kind is a bad request.
    /// </summary>
    public async Task<Result<DevExpressLoadOptions, Error>> WithLayoutAsync(DevExpressLoadOptions options, CancellationToken ct = default)
    {
        Ensure.Ensure.ThrowIfNull(options);
        if (options.Layout is not { } id)
            return Result<DevExpressLoadOptions, Error>.Success(options);
        if (SignedIn() is not { } caller)
            return Result<DevExpressLoadOptions, Error>.Failure(NotSignedIn());

        var record = await FindVisibleAsync(caller, id, ct).ConfigureAwait(false);
        if (record is null)
            return Result<DevExpressLoadOptions, Error>.Failure(NotFound(id));
        if (record.Kind != GridLayout.Kind)
            return Result<DevExpressLoadOptions, Error>.Failure(new BadRequestError { Field = "layout", Reason = $"{id} is a '{record.Kind}', not a grid layout." });

        var layout = JsonSerializer.Deserialize(record.Payload, UserDataJsonContext.Default.GridLayout)
                     ?? throw new InvalidOperationException($"The grid layout {id} holds no layout: it was not written by this store.");
        return Result<DevExpressLoadOptions, Error>.Success(GridLayouts.Apply(options, layout));
    }
}
