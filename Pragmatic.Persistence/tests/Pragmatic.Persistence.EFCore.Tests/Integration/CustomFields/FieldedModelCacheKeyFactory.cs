using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary>
///     One model per provider: <see cref="FieldedContext" /> builds a different translation for each, and EF Core caches the model by the
///     context's type alone, so the second provider in a run would get the first one's functions.
/// </summary>
public sealed class FieldedModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) => (context.GetType(), ((FieldedContext)context).Provider, designTime);
}
