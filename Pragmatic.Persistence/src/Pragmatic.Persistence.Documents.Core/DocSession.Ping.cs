namespace Pragmatic.Persistence.Documents;

public sealed partial class DocSession
{
    /// <summary>
    ///     Asks the database to answer: MongoDB's <c>ping</c> command on <see cref="Database" />, or a read of the Cosmos DB database's
    ///     resource. Throws what the client throws when it does not answer: the host's health check reads that.
    /// </summary>
    public async Task<bool> PingAsync(CancellationToken ct = default)
    {
        if (Mongo is { } mongo)
        {
            await mongo.RunCommandAsync(Database, static w => w.Write("ping", 1), ct).ConfigureAwait(false);
            return true;
        }

        var link = "dbs/" + Database;
        await Cosmos!.SendAsync(HttpMethod.Get, "dbs", link, link, null, null, ct: ct).ConfigureAwait(false);
        return true;
    }
}
