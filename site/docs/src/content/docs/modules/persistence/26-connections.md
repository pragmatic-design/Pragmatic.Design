---
title: "Connections per purpose"
description: "A database can have up to three connections, and each one can sign in as its own database user:"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Persistence/docs/26-connections.md
sidebar:
  order: 27
---
A database can have up to three connections, and each one can sign in as its own database user:

| Purpose | Used by | Declared with |
|---|---|---|
| Write | mutations, domain actions, every read inside a write or a transaction | `ConfigKey` |
| Read | declared queries (`[Query<T,R>]`) and read endpoints (`GET`, `HEAD`) | `ReadConfigKey` |
| Migrate | Pragmatic Migrations | `MigrationConfigKey` |

A purpose with no key, or with a key that has no value, uses the Write connection. The Read connection can be a replica, or the
primary under a read-only account. The purpose decides only which connection is opened. A query's filters are the same on every
connection: the tenant, `[VisibleWhen]`, the owner and the scopes.

```csharp
[PragmaticDatabase(Provider = DatabaseProvider.PostgreSql,
    ConfigKey = "ConnectionStrings:App",
    ReadConfigKey = "ConnectionStrings:App:Read")]
public sealed class AppDatabase : PragmaticDatabase;
```

```json
{
  "ConnectionStrings": {
    "App": "Host=primary;Database=app;Username=app_writer;Password=…",
    "App:Read": "Host=replica;Database=app;Username=app_reader;Password=…"
  }
}
```

Without `App:Read` the application reads its primary, as it did before the key existed. The key can be declared in code and given a
value only in the environments that have a replica.

## What reads where

The connection is chosen when it opens, from the purpose of the operation that is running:

- **A declared query** reads on the Read connection, and so does every repository read it makes.
- **A read endpoint** (`GET` or `HEAD`) reads on the Read connection.
- **A mutation or a domain action** writes on the Write connection, and its own reads go there too: the row it loads is the row it
  writes.
- **Inside a transaction** everything stays on the connection the transaction began on, which is the Write connection.

A request can do both. A read endpoint that calls a mutation reads on the replica until the mutation starts, and on the primary from then
until it ends.

⚠️ A save made inside a read is not moved to the primary. It goes to the Read connection, and that connection refuses it: a replica is
read-only, and a read-only account has no write grant. To write from a read endpoint, call a mutation.

## Reading your own writes

A replica is behind its primary, usually by milliseconds and sometimes by more. A caller who has just written and then reads the same row
could find the old row, or none. Two things prevent that.

**The window after a write.** After a mutation succeeds, the caller's reads go to the primary for a few seconds. The window belongs to one
user in one tenant: other callers keep reading the replica.

```csharp
services.AddSingleton(new ReadYourWritesOptions { Window = TimeSpan.FromSeconds(10) }); // default 5 s; TimeSpan.Zero turns it off
```

The window is stored in the application's `ICacheStack` when there is one. With a distributed layer in that stack, every instance of a
scaled-out host knows about it. Without one, the window is kept in the instance's memory, and only the instance that ran the mutation
knows.

**`[ReadFromPrimary]` on a query** sends that query to the primary every time. Use it for a check that must see the latest row, for example
whether a code is already taken:

```csharp
[Query<Property, PropertySummaryDto>]
[Endpoint(HttpVerb.Get, "api/properties/codes")]
[ReadFromPrimary]
public partial class FindPropertyCodesQuery
{
    [Filter(Operator = FilterOperator.StartsWith)]
    public string? Code { get; init; }
}
```

Code that is not a declared query can choose too:

```csharp
using (ConnectionRouting.Primary()) { /* every connection opened here is the Write connection */ }
using (ConnectionRouting.Read())    { /* the Read connection, unless an outer scope pinned the primary */ }
```

## Different users, different rights

Each connection can sign in as its own database user. The application then cannot write through its readers, even by mistake, and a
database administrator can see which kind of operation is running. Migrations can be the only connection with DDL rights.

⚠️ Row-level security in the database works per user. If the database applies policies (PostgreSQL `CREATE POLICY`, SQL Server security
predicates), give the reader the same policies as the writer. Otherwise the two connections return different rows for the same query.
Pragmatic's own filters do not depend on the connection; the database's policies do.

## Tenants with a database of their own

A tenant can have its own Read and Migrate connections, on `TenantInfo`:

```csharp
new TenantInfo
{
    TenantId = "acme",
    ConnectionString = "Host=acme-primary;…",
    ReadConnectionString = "Host=acme-replica;…",       // null: the tenant reads its primary
    MigrationConnectionString = "Host=acme-primary;Username=acme_owner;…", // null: migrated over ConnectionString
};
```

`ToString()` masks all three. A tenant without its own database (`ConnectionString` null) uses the shared database's connections.

## Replica lag in `/health`

On EF Core, the host adds a contributor for each database that declares a `ReadConfigKey`: `Database.{Name}.Read`. It opens the database's
context on the Read connection and asks for the lag:

| Provider | How the lag is measured |
|---|---|
| PostgreSQL | `now() - pg_last_xact_replay_timestamp()` on a standby; 0 on a server that is not in recovery |
| SQL Server | `secondary_lag_seconds` of the local replica in an availability group; 0 outside a group |
| any other | not measurable: the report says the connection answered and that its lag is not measurable |

The contributor reports Healthy up to `MaxLag` (30 seconds by default), Degraded above that, and Unhealthy when the Read connection does not
answer. A degraded replica still serves reads.

An engine host registers the same contributor (`ReplicaLagHealthContributor`) with its engine's probe. The Sql engine measures the lag by
dialect, as above. On MongoDB the probe pings the read client and reports the lag not measurable.

```csharp
services.AddSingleton<IHostHealthContributor>(sp => new ReplicaLagHealthContributor(
    "AppDatabase", sp.GetRequiredService<IServiceScopeFactory>(),
    (scope, ct) => SqlReplicaLag.ProbeAsync(scope.GetRequiredKeyedService<SqlSession>(typeof(CatalogBoundary)), ct)));
// documents: DocReplicaLag.ProbeAsync(scope.GetRequiredKeyedService<DocSession>(typeof(CatalogBoundary)), ct)
```

## On the Sql and documents engines

An engine host builds its own sessions, so it also wires their read connection. Nothing is generated for it.

```csharp
// Sql engine: reads open the read connection; a transaction keeps them on the session's own connection.
new SqlSession(primaryConnection, SqlDialect.PostgreSql)
{
    ReadConnection = readDataSource.OpenConnection,
    ReadsOnReadConnection = SqlReadRouting.ReadsOnReadConnection,
};

// Documents engine, on MongoDB: reads use the read client (a secondary, or a read-only user).
new DocSession(primaryClient, "app")
{
    ReadClient = secondaryClient,
    ReadDatabase = "app",
    ReadsOnReadConnection = DocReadRouting.ReadsOnReadConnection,
};
```

The choice is made when a chain starts (`session.Query<T>()`, and on the Sql engine also `Sql<T>()`, `Batch()` and a function), so each
query runs on one connection from start to end. `examples/showcase/engines` wires both.

Not covered yet:

- `SqlSessionPool` has no read connection. Its sessions read the connection the pool opened.
- A `DocSession` on Cosmos DB has no read client. Cosmos DB chooses the region it reads from in the `CosmosClient` options
  (`ApplicationPreferredRegions`).
