using Pragmatic.Persistence.Documents;
using Pragmatic.Persistence.Documents.Mongo.Bson;
using Xunit;

namespace PragmaticDocuments.Tests;

/// <summary>
///     An <c>[OptionSet]</c> member of an entity the documents engine persists is stored as its key, as EF Core's branch and the Sql engine store
///     it: written, read back, and compared in a chain with an enum constant and with a list of values, each bound as its key. MongoDB and Cosmos DB.
/// </summary>
[Collection("document servers")]
public class AnOptionSetIsStoredAsItsKeyTests(DocumentServers servers)
{
    [Theory]
    [MemberData(nameof(DocumentServers.Stores), MemberType = typeof(DocumentServers))]
    public async Task An_option_set_round_trips_and_is_compared_as_its_key(Store store)
    {
        var session = servers.Session(store);
        if (store == Store.Cosmos)
            await session.EnsureContainerAsync<Consignment>();
        var code = "C-" + Guid.NewGuid().ToString("N")[..10];
        var shipped = Consignment.Create();
        shipped.Code = code;
        shipped.State = ConsignmentState.Shipped;
        shipped.Previous = ConsignmentState.Packed;
        var delivered = Consignment.Create();
        delivered.Code = code;
        delivered.State = ConsignmentState.Delivered;
        var writing = UnitOfWorkTests.UnitOfWork(session);
        var repository = new Consignment.DocRepository(writing);
        repository.Add(shipped);
        repository.Add(delivered);
        await writing.SaveChangesAsync();

        var byConstant = Assert.Single(await session.Query<Consignment>().Where((c, k) => c.Code == k && c.State == ConsignmentState.Shipped, code).ToListAsync());
        Assert.Equal((shipped.Id, ConsignmentState.Shipped, (ConsignmentState?)ConsignmentState.Packed), (byConstant.Id, byConstant.State, byConstant.Previous));

        var byList = Assert.Single(await session.Query<Consignment>()
            .Where((c, a) => c.Code == a.Code && a.States.Contains(c.State), (Code: code, States: new List<ConsignmentState> { ConsignmentState.Delivered }))
            .ToListAsync());
        Assert.Equal(delivered.Id, byList.Id);
        Assert.Null(byList.Previous);

        // Grouped by the option set: each group's key read back from the key the documents hold. A GroupBy is translated for MongoDB only.
        if (store != Store.Mongo)
            return;
        var groups = await session.Query<Consignment>().Where((c, k) => c.Code == k, code).GroupBy(c => c.State).Select(g => new { State = g.Key, Count = g.Count() }).ToListAsync();
        Assert.Equal([(ConsignmentState.Shipped, 1), (ConsignmentState.Delivered, 1)], groups.Select(g => (g.State, g.Count)).OrderBy(g => g.State));
    }

    /// <summary>What the document holds is the key, as text: a renamed or reordered member would leave it readable.</summary>
    [Fact]
    public void The_document_holds_the_key()
    {
        var consignment = Consignment.Create();
        consignment.State = ConsignmentState.Shipped;
        consignment.Previous = ConsignmentState.Packed;

        var w = new BsonWriter();
        w.StartDocument();
        WriteEvery(w, consignment);
        w.EndDocument();
        var written = new BsonDocument(w.Written.ToArray());

        Assert.True(written.TryGetString(nameof(Consignment.State), out var state));
        Assert.True(written.TryGetString(nameof(Consignment.Previous), out var previous));
        Assert.Equal(("on-the-road", "packed"), (state, previous));
    }

    /// <summary>Every field of <paramref name="entity" />, as a unit of work's save writes the changed ones (<see cref="IDocumentTracked{TSelf}" />).</summary>
    private static void WriteEvery<T>(BsonWriter w, T entity) where T : IDocumentTracked<T> => T.WriteSet(w, entity, ulong.MaxValue);
}
