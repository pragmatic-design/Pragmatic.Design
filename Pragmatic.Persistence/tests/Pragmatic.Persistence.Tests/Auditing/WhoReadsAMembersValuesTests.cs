using Pragmatic.Persistence.Auditing;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Tests.Fakes;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.Auditing;

/// <summary>Who reads a member's values in the history (#1137): every reader without a permission on it, only its holders with one.</summary>
public class WhoReadsAMembersValuesTests
{
    private static readonly IReadOnlyList<AuditMember> Members =
    [
        new("Name", AuditValue.Full, null, false),
        new("Salary", AuditValue.Full, "hr.employee.read-salary", false),
    ];

    [Fact]
    public void AMemberWithoutAPermission_IsReadByAnyReader()
        => AuditHistory.CanRead(Members, "Name", new FakeCurrentUser(true)).Should().BeTrue();

    [Fact]
    public void AMemberWithAPermission_IsReadByItsHolder()
        => AuditHistory.CanRead(Members, "Salary", new FakeCurrentUser(true, ["hr.employee.read-salary"])).Should().BeTrue();

    [Fact]
    public void AMemberWithAPermission_IsNotReadByAnotherCaller_NorByNoCaller()
    {
        AuditHistory.CanRead(Members, "Salary", new FakeCurrentUser(true, ["hr.employee.read"])).Should().BeFalse();
        AuditHistory.CanRead(Members, "Salary", null).Should().BeFalse();
    }

    /// <summary>A member the entity no longer declares: nothing says who may read it, so nobody reads its values.</summary>
    [Fact]
    public void AMemberNoLongerDeclared_IsReadByNobody()
        => AuditHistory.CanRead(Members, "Nickname", new FakeCurrentUser(true, ["hr.employee.read-salary"])).Should().BeFalse();
}
