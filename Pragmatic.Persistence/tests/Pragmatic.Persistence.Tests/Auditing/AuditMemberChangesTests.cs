using Pragmatic.Persistence.Auditing;
using Pragmatic.Persistence.Entity;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.Auditing;

/// <summary>
///     What one write of an <c>[Audited]</c> entity records member by member (#1137), the same for every store's writer: the members that changed,
///     each as its declaration says, and nothing of a personal member inside an erasure.
/// </summary>
public class AuditMemberChangesTests
{
    private sealed class Customer(string name, decimal credit, string notes, string email) : IAuditedEntity
    {
        private static readonly IReadOnlyList<AuditMember> Members =
        [
            new("Name", AuditValue.Full, null, false),
            new("Credit", AuditValue.Full, null, false),
            new("Notes", AuditValue.ChangedOnly, null, false),
            new("Email", AuditValue.Full, null, true),
        ];

        public string Name { get; set; } = name;
        public decimal Credit { get; set; } = credit;
        public string Notes { get; set; } = notes;
        public string Email { get; set; } = email;

        IReadOnlyList<AuditMember> IAuditedEntity.AuditMembers => Members;

        object?[] IAuditedEntity.AuditValues() => [Name, Credit, Notes, Email];
    }

    private static object?[] Snapshot(Customer customer) => ((IAuditedEntity)customer).AuditValues();

    [Fact]
    public void AnUpdate_RecordsTheMembersThatChanged_AndOnlyThose()
    {
        var customer = new Customer("Ada", 10m, "vip", "ada@example.test");
        var before = Snapshot(customer);
        customer.Name = "Ada L.";
        customer.Credit = 12.5m;

        var changes = AuditMemberChanges.Of(customer, before, deleted: false);

        changes.Should().BeEquivalentTo(
        [
            new AuditMemberChange("Name", AuditRecorded.Values, false, "Ada", "Ada L."),
            new AuditMemberChange("Credit", AuditRecorded.Values, false, "10", "12.5"),
        ]);
    }

    /// <summary>The database gives a decimal back with its scale: 10.00 is the 10 the entity holds, and not a change.</summary>
    [Fact]
    public void AnEqualValueWithAnotherText_IsNotAChange()
    {
        var customer = new Customer("Ada", 10m, "vip", "ada@example.test");
        object?[] read = ["Ada", 10.00m, "vip", "ada@example.test"];

        AuditMemberChanges.Of(customer, read, deleted: false).Should().BeEmpty();
    }

    [Fact]
    public void AnInsert_RecordsTheValuesSet_AndADelete_TheValuesRemoved()
    {
        var customer = new Customer("Ada", 0m, "", "ada@example.test");

        AuditMemberChanges.Of(customer, original: null, deleted: false).Select(c => (c.Member, c.OldValue, c.NewValue)).Should()
            .BeEquivalentTo([("Name", (string?)null, (string?)"Ada"), ("Credit", null, "0"), ("Notes", null, null), ("Email", null, "ada@example.test")]);
        AuditMemberChanges.Of(customer, Snapshot(customer), deleted: true).Select(c => (c.Member, c.OldValue, c.NewValue)).Should()
            .BeEquivalentTo([("Name", (string?)"Ada", (string?)null), ("Credit", "0", null), ("Notes", null, null), ("Email", "ada@example.test", null)]);
    }

    /// <summary>A member declared <c>ChangedOnly</c> is recorded as changed, and its values are not kept.</summary>
    [Fact]
    public void AChangedOnlyMember_KeepsNoValue()
    {
        var customer = new Customer("Ada", 0m, "vip", "ada@example.test");
        var before = Snapshot(customer);
        customer.Notes = "regular";

        AuditMemberChanges.Of(customer, before, deleted: false).Should().ContainSingle().Which.Should()
            .Be(new AuditMemberChange("Notes", AuditRecorded.ChangedOnly, false, null, null));
    }

    /// <summary>Inside an erasure a personal member is recorded as redacted: the write that erases it keeps no copy of it.</summary>
    [Fact]
    public void InsideAnErasure_APersonalMemberIsRedacted_AndTheOthersAreNot()
    {
        var customer = new Customer("Ada", 0m, "vip", "ada@example.test");
        var before = Snapshot(customer);
        customer.Email = "erased-1";
        customer.Name = "Anonymous";

        IReadOnlyList<AuditMemberChange> changes;
        using (AuditHistoryScope.Erasing())
            changes = AuditMemberChanges.Of(customer, before, deleted: false);

        changes.Should().BeEquivalentTo(
        [
            new AuditMemberChange("Name", AuditRecorded.Values, false, "Ada", "Anonymous"),
            new AuditMemberChange("Email", AuditRecorded.Redacted, true, null, null),
        ]);
        AuditHistoryScope.IsErasing.Should().BeFalse("the scope ends with its using");
    }

    /// <summary>The control: outside the erasure the same write keeps the personal member's values.</summary>
    [Fact]
    public void OutsideAnErasure_APersonalMemberKeepsItsValues()
    {
        var customer = new Customer("Ada", 0m, "vip", "ada@example.test");
        var before = Snapshot(customer);
        customer.Email = "ada@new.test";

        AuditMemberChanges.Of(customer, before, deleted: false).Should().ContainSingle().Which.Should()
            .Be(new AuditMemberChange("Email", AuditRecorded.Values, true, "ada@example.test", "ada@new.test"));
    }
}
