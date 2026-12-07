using System.Linq.Expressions;

namespace Pragmatic.Persistence.Sql.Core.Tests.SeenProjections;

public sealed class OpenSeenRegions : VisibilityRule<SeenRegion>
{
    public override Expression<Func<SeenRegion, bool>> ToExpression() => r => !r.IsClosed;
}
