using Pragmatic.Persistence.Documents.Mongo;

namespace Showcase.Host;

/// <summary>The App database's read client and the database it names when ConnectionStrings:App:Read is set, nulls otherwise (#1146).</summary>
internal sealed class ReadClient(MongoSettings? settings) : IAsyncDisposable
{
    public MongoClient? Client { get; } = settings is null ? null : new MongoClient(settings);

    public string? Database { get; } = settings?.Database;

    public ValueTask DisposeAsync() => Client?.DisposeAsync() ?? ValueTask.CompletedTask;
}
