using Npgsql;

namespace Showcase.Host;

/// <summary>The App database's read data source when ConnectionStrings:App:Read is set, null otherwise (#1146).</summary>
internal sealed class ReadDataSource(NpgsqlDataSource? source) : IAsyncDisposable
{
    public NpgsqlDataSource? Source { get; } = source;

    public ValueTask DisposeAsync() => Source?.DisposeAsync() ?? ValueTask.CompletedTask;
}
