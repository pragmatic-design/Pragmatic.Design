using System.Diagnostics.CodeAnalysis;
using Pragmatic.Persistence.Associations;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Repository;
using Pragmatic.Specification;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.Associations;

/// <summary>
///     <see cref="AssociationWriteJudge" />: the decision every engine's save takes on a link and on a delete, over a store that answers as an
///     engine would.
/// </summary>
public sealed class AssociationWriteJudgeTests
{
    static AssociationWriteJudgeTests()
    {
        AssociationRules.Register(new AssociationRule(typeof(JudgedLink), [
            new AssociationPair(nameof(JudgedCustomer), typeof(JudgedCustomer), nameof(JudgedFile), typeof(JudgedFile), AssociationDelete.Refuse, AssociationDelete.Cascade),
            new AssociationPair(nameof(JudgedProject), typeof(JudgedProject), nameof(JudgedFile), typeof(JudgedFile), AssociationDelete.Hide, AssociationDelete.Hide),
        ],
            LinksOf: static async (store, side, name, key, ct) => [.. await store.FindAsync(side == AssociationSide.Parent
                ? Spec<JudgedLink>.Where(e => e.ParentType == name && e.ParentId == key)
                : Spec<JudgedLink>.Where(e => e.ChildType == name && e.ChildId == key), ct)],
            // Any other link of the same records: the generated specification also compares the role and the period.
            Overlaps: static (store, link, ct) => store.ExistsAsync(
                Spec<JudgedLink>.Where(e => e.ParentId == link.ParentId && e.ChildId == link.ChildId && e.PersistenceId != ((JudgedLink)link).PersistenceId), ct)));
    }

    private readonly FakeStore _store = new();

    [Fact]
    public async Task ALinkOfADeclaredPair_BetweenVisibleRecords_IsLetThrough()
    {
        var (customer, file) = (_store.Add(new JudgedCustomer()), _store.Add(new JudgedFile()));

        var removed = await Judge(Added(Link(customer, file)));

        removed.Should().BeEmpty();
    }

    [Fact]
    public async Task APairTheEntityDoesNotDeclare_IsRefused()
    {
        var (file, customer) = (_store.Add(new JudgedFile()), _store.Add(new JudgedCustomer()));
        var link = new JudgedLink { ParentType = nameof(JudgedFile), ParentId = file.PersistenceId, ChildType = nameof(JudgedCustomer), ChildId = customer.PersistenceId };

        (await Refusal(Added(link))).Reason.Should().Be(AssociationRefusal.PairNotDeclared);
    }

    [Fact]
    public async Task ARecordTheStoreDoesNotFind_IsRefusedAsNotFound()
    {
        var customer = _store.Add(new JudgedCustomer());
        var hidden = new JudgedFile(); // deleted, another tenant's, or never written: the store does not return it

        var refusal = await Refusal(Added(Link(customer, hidden)));

        refusal.Reason.Should().Be(AssociationRefusal.RecordNotFound);
        refusal.RecordType.Should().Be(nameof(JudgedFile));
        refusal.RecordId.Should().Be(hidden.PersistenceId.ToString());
    }

    [Fact]
    public async Task AFrozenRecord_IsRefused()
    {
        var customer = _store.Add(new JudgedCustomer { IsFrozen = true });
        var file = _store.Add(new JudgedFile());

        (await Refusal(Added(Link(customer, file)))).Reason.Should().Be(AssociationRefusal.RecordFrozen);
    }

    [Fact]
    public async Task AnOverlappingLink_IsRefused_AndAChangedOneIsJudgedToo()
    {
        var (customer, file) = (_store.Add(new JudgedCustomer()), _store.Add(new JudgedFile()));
        var existing = Link(customer, file);
        _store.Links.Add(existing);

        (await Refusal(Added(Link(customer, file)))).Reason.Should().Be(AssociationRefusal.Overlapping);
        (await Refusal(new AssociationWrite(Link(customer, file), AssociationWriteKind.Modified))).Reason.Should().Be(AssociationRefusal.Overlapping);
        (await Judge(new AssociationWrite(existing, AssociationWriteKind.Modified))).Should().BeEmpty();
    }

    [Fact]
    public async Task ARemovedLink_IsNotJudged()
    {
        var link = Link(new JudgedCustomer(), new JudgedFile());

        (await Judge(new AssociationWrite(link, AssociationWriteKind.Removed))).Should().BeEmpty();
    }

    [Fact]
    public async Task DeletingARecordWhosePairRefuses_IsRefusedWhileItHasLinks()
    {
        var (customer, file) = (_store.Add(new JudgedCustomer()), _store.Add(new JudgedFile()));
        _store.Links.Add(Link(customer, file));

        var refusal = await Refusal(new AssociationWrite(customer, AssociationWriteKind.Removed));

        refusal.Reason.Should().Be(AssociationRefusal.StillLinked);
        refusal.RecordType.Should().Be(nameof(JudgedCustomer));
        (await Judge(new AssociationWrite(_store.Add(new JudgedCustomer()), AssociationWriteKind.Removed))).Should().BeEmpty();
    }

    [Fact]
    public async Task DeletingARecordWhosePairCascades_RemovesItsLinks_AndOneThatHides_KeepsThem()
    {
        var (customer, project, file) = (_store.Add(new JudgedCustomer()), _store.Add(new JudgedProject()), _store.Add(new JudgedFile()));
        var toCustomer = Link(customer, file);
        var toProject = new JudgedLink { ParentType = nameof(JudgedProject), ParentId = project.PersistenceId, ChildType = nameof(JudgedFile), ChildId = file.PersistenceId };
        _store.Links.AddRange([toCustomer, toProject]);

        var removed = await Judge(new AssociationWrite(file, AssociationWriteKind.Removed));

        removed.Should().BeEquivalentTo(new IAssociation[] { toCustomer });
    }

    [Fact]
    public async Task ALinkTheSaveRemovesToo_IsNotCountedAgainstTheDelete()
    {
        var (customer, file) = (_store.Add(new JudgedCustomer()), _store.Add(new JudgedFile()));
        var link = Link(customer, file);
        _store.Links.Add(link);

        (await Judge(new AssociationWrite(customer, AssociationWriteKind.Removed), new AssociationWrite(link, AssociationWriteKind.Removed))).Should().BeEmpty();
    }

    private static JudgedLink Link(JudgedCustomer customer, JudgedFile file) => new()
    {
        ParentType = nameof(JudgedCustomer), ParentId = customer.PersistenceId, ChildType = nameof(JudgedFile), ChildId = file.PersistenceId,
    };

    private static AssociationWrite Added(JudgedLink link) => new(link, AssociationWriteKind.Added);

    private async Task<IReadOnlyList<IAssociation>> Judge(params AssociationWrite[] writes)
        => await new AssociationWriteJudge(_store).JudgeAsync(writes, CancellationToken.None);

    private async Task<AssociationError> Refusal(params AssociationWrite[] writes)
    {
        var thrown = await Assert.ThrowsAsync<PersistenceRuleViolationException>(() => Judge(writes));
        return thrown.Error.Should().BeOfType<AssociationError>().Subject;
    }

    private sealed class FakeStore : IAssociationStore
    {
        private readonly Dictionary<(Type, Guid), object> _records = [];

        public List<JudgedLink> Links { get; } = [];

        public T Add<T>(T record) where T : IEntity
        {
            _records[(typeof(T), record.PersistenceId)] = record;
            return record;
        }

        public ValueTask<object?> FindRecordAsync([DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] Type type, Guid key, CancellationToken ct)
            => new(_records.GetValueOrDefault((type, key)));

        public ValueTask<IReadOnlyList<T>> FindAsync<[DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] T>(Specification<T> spec, CancellationToken ct)
            where T : class
            => new(Links.OfType<T>().Where(spec.ToExpression().Compile()).ToList());

        public async ValueTask<bool> ExistsAsync<[DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] T>(Specification<T> spec, CancellationToken ct)
            where T : class
            => (await FindAsync(spec, ct)).Count > 0;
    }
}
