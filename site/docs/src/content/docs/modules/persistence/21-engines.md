---
title: "Engines: EF Core, Sql, documents"
description: "A boundary's entities are written once, with Pragmatic's attributes. Which engine stores them is the boundary's"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Persistence/docs/21-engines.md
sidebar:
  order: 22
---
A boundary's entities are written once, with Pragmatic's attributes. Which engine stores them is the boundary's
choice: EF Core, the Sql engine, or the documents engine (MongoDB, Azure Cosmos DB). The entity, its repository
contract, its actions and its endpoints are the same on all three. This page covers what changes when the engine
is not EF Core.

## When to choose which

- **EF Core** is the default and the most complete: `IQueryable`, every query strategy, EF Core migrations.
- **Sql engine** when the statements must be known at build time. Each LINQ chain is translated to SQL by the
  generator, nothing builds an expression tree per call, and the path is AOT-friendly. It runs on PostgreSQL,
  SQL Server, SQLite, MySQL and Oracle.
- **Documents engine** when an aggregate reads and writes as a whole: one document per entity, on MongoDB or
  Cosmos DB, its chains translated at build time as well.

Two boundaries of one host can use two engines (an EF Core catalog and a documents archive, for example).

## Putting a boundary on an engine

Reference the engine's bridge and name it on the boundary:

| Engine | Package | Marker |
|---|---|---|
| Sql | `Pragmatic.Persistence.Sql` | `[PersistenceEngine(PersistenceEngineKind.Sql)]` |
| Documents | `Pragmatic.Persistence.Documents` | `[PersistenceEngine(PersistenceEngineKind.Documents)]` |

```csharp
[Boundary]
[PersistenceEngine(PersistenceEngineKind.Sql)]
public partial class ReportingBoundary;
```

The marker is optional while the compilation references one engine. With two or more, a boundary that names none
is `PRAG0743`, and naming an engine the compilation does not reference is `PRAG0744` ([`[PersistenceEngine]`](/modules/persistence/03-attributes/#persistenceengine)).

A relation between entities on different engines keeps only the key. Across boundaries that is already what a relation
generates; `[ReadAccess<T>]` for an entity on another engine would add a navigation no engine can join, and a
many-to-many has no key to keep, so both are `PRAG0745`. Store the other side's id, and read that side through its own
boundary.

On the same engine, a boundary reads another module's entities (`[ReadAccess<T>]`, a relation to them) as its own:
a chain filters on their columns, a declared query projects their fields (`[MapProperty("Property.Name")]`), and
their `[VisibleWhen]` rules hide their rows here too. The other module is compiled already, so the generator reads
it from its assembly:

- its entities' members, the generated ones included (a foreign key, a private setter);
- on the Sql engine, the source of its rules, which its own build states in
  `[assembly: VisibilityRuleSource<TRule>(…)]`. A rule whose predicate reads something only its module can reach (a
  member of the rule, a non-public member of another type) does not bind there, and is reported as untranslated
  where the entity is read;
- on the documents engine, the reader and the filters its own build compiled into the document type.

## Registering the session

The generator writes `Add{Boundary}Persistence` for each boundary an engine serves. It registers the boundary's
unit of work (keyed by the boundary's type), its session, and each entity's `IRepository<T>` and
`IReadRepository<T>`. The session is the application's to open, because only the application knows its
connection:

```csharp
services.AddReportingBoundaryPersistence((sp, filters) =>
    new SqlSession(new NpgsqlConnection(connectionString), SqlDialect.PostgreSql) { Filters = filters });

services.AddArchiveBoundaryPersistence((sp, filters) =>
    new DocSession(mongoClient, "archive") { Filters = filters });
```

- The factory runs once per scope (a request), with the filters the generator built from the request's services:
  tenant, current user, soft delete, data scopes. Passing them on as `Filters` is what applies them.
- A `SqlSession` owns its connection and disposes it with the scope.
- With Pragmatic.MultiTenancy referenced, the unit of work reads `MultiTenancyOptions.RequireTenant` (on by default, as on EF
  Core): a tenant's entity written with no tenant resolved is refused with `TenantNotResolvedException`.
- In a Pragmatic host the call goes in the `configure` callback of `PragmaticApp.RunAsync`, or anywhere the
  host's services are registered.
- Every `ICommitObserver` registered in DI is attached to the session the factory returns (`SqlCommitObservers.Attach`,
  `DocCommitObservers.Attach`), so it sees every write the request makes through it, including a transaction an
  operation opens on the session itself.
- Reads can go to a replica: give the session a `ReadConnection` (Sql) or a `ReadClient` (documents) with
  `ReadsOnReadConnection` from `SqlReadRouting` or `DocReadRouting`. A declared query and a read endpoint then read there,
  and a write and a transaction stay on the session's own connection. [Connections per purpose](/modules/persistence/26-connections/#on-the-sql-and-documents-engines)
  has the wiring and what is not covered yet.

## Seeing what was committed

`ICommitObserver` (Pragmatic.Persistence) sees the entities a boundary writes, on all three engines. EF Core reaches it
through an interceptor the generated `DbContext` registration adds when an observer is registered, and the engines
through their sessions. `Writing` runs before the write; throwing from it refuses the write, and nothing is written.
`Committed` runs after the commit that carried the entries succeeded, before the caller sees it; throwing from it is what a
lost acknowledgement looks like. A write outside a transaction is its own commit. A write inside one is reported at its
commit, never after a rollback, and a rollback to a savepoint forgets what was written after it.

```csharp
services.AddSingleton<ICommitObserver, LookupReloader>();
```

- The entries are entities with their state (`Added`, `Modified`, `Deleted`), never statements: a set-based update or
  delete names no entity and is not reported. A `[SoftDelete]` row's delete is reported as the update it is.
- On EF Core the savepoints are followed as a stack, because its transaction events do not name them: a rollback goes
  back to the latest savepoint still set.

## Schema

- **Sql engine.** A database whose boundaries the engine serves gets the generated `{Database}Schema`, with the
  same tables EF Core's branch would describe. A host that references Pragmatic.Migrations migrates it at start, as
  it migrates an EF Core database, and on demand. A column's length is Pragmatic.Validation's `[MaxLength(n)]` on a
  string or binary property, read the same way by both engines and by EF Core's branch: the rule and the column are
  one attribute, and DataAnnotations' `[MaxLength]`/`[StringLength]` bound nothing. On SQL Server, MySQL and Oracle
  a binary with `[MaxLength(n)]` is a binary of that length, so an index can hold it. A length past what the
  database creates is its large type: past 4,000 characters `nvarchar(max)` on SQL Server and `CLOB` on Oracle,
  past 16,383 `longtext` on MySQL; a binary past 8,000 bytes `varbinary(max)`, past 2,000 `BLOB` on Oracle, past
  65,535 `longblob` on MySQL. ⚠️ On Oracle a `CLOB` compares with no `=` and is no index key, so a filter by
  equality on such a column is refused there. On MySQL a row holds 65,535 bytes across its sized columns, and a
  table past it is reported (**PRAG3040**). A decimal is `numeric(18,2)` (`decimal(18,2)`, `NUMBER(18,2)`) unless it
  declares `[Precision(p, s)]` (`Pragmatic.Persistence.Entity`), read by both engines and EF Core's branch alike; a
  value with more decimals than its parameter was typed with is sent at its own scale, and the column rounds it to
  what it declares. SQLite stores every decimal as `REAL`.
- **Documents engine.** A boundary gets the generated `{Boundary}DocSchema`: its collections, their indexes, their
  Cosmos DB partition keys and composite indexes. A Pragmatic host applies it at start through the boundary's
  session. What the backend cannot apply stops the start, and so does a boundary whose session nothing
  registered: the message names the `Add{Boundary}Persistence` call that is missing. A refusal the backend has no
  means for and the mutation's check holds (a temporal relation's on Cosmos DB) is reported as `MutationOnly`, and
  does not stop it.

## Naming convention

By default a table is the type's name pluralised (`OrderLines`) and a column is the property's name (`CustomerId`).
`PragmaticNamingConvention` set to `SnakeCase` makes every name the generator derives snake_case, on the three
engines and in the schema the migrator applies: `order_lines.customer_id`, `IX_order_lines_customer_id`, and on the
documents engine the collection and the fields. Pluralising comes first, then the case: `OrderLine` is `order_lines`.

```xml
<!-- Directory.Build.props: once for the solution -->
<PropertyGroup>
  <PragmaticNamingConvention>SnakeCase</PragmaticNamingConvention>
</PropertyGroup>
```

- **A name you write is kept as written.** `[Table("Sales")]` and `[Column("SKU")]` stay as declared. The documents
  engine reads no `[Column]`, so such a member keeps its property name as its field
  (`Sku`). `_id`, `_v` and a `[Document("name")]` collection are not renamed.
- **A package's tables keep their names.** The outbox, the audit trail, the job store, an entity a
  `[UsePackage]` brings in: a type follows the convention of the project that declares it, so a package compiled
  without the property keeps its names under either convention.
- **One convention per solution.** A module names some of its tables in its own build, and the host names the rest;
  a module built under another convention is **PRAG0656** in the host. Set the property in
  `Directory.Build.props`, not in one project.
- ⚠️ **On an existing database, switching changes every name, and the migrator renames nothing.** It compares the
  new schema with the database and plans the difference: each old table a `DROP TABLE` (a breaking change) beside a
  new, empty one. Switch on a new database, or move the data yourself.

On EF Core the tables, keys and indexes the generator configures are renamed when it writes the configuration;
the columns EF Core derives on its own (a property no attribute names, a shadow foreign key) are renamed in the
generated `OnModelCreating`, before `OnModelCreatingPartial`.

## What is the same

These work on every engine, from the same declarations:

- the repository's reads and writes, specifications, and the unit of work's save, with its stamps (created,
  modified, owner, tenant) and soft delete;
- the query filters: soft delete, tenant, owner, data scopes, permission-based visibility. They filter a read's root
  and its collections. A to-one navigation the read reaches (a projected `Guest.FirstName`, an include of
  `Reservation.Guest`) keeps the target's tenant, soft delete and `[VisibleWhen]` rules but not its owner, scopes or
  temporal window, as on EF Core: a caller who reads a reservation reads its guest's name, whoever owns the guest,
  and a required navigation never hides the row reading it for those. A declared `[Join<T>]` reads its side through
  every filter;
- declared queries (`[Query]`), the generated actions and endpoints, and `[LoadEntity]` loads;
- a `[GridFilter]`'s `LoadAsync(repository)`: its filters, its sorts and its page, read through
  `IReadRepository<T>.PageAsync` with the total. The engine compiles a sort key for each member a grid filter of the
  entity sorts by; a sort through a navigation is reported (`PRAG3034`, `PRAG3109`) and refused. `Apply(IQueryable)`
  is EF Core's;
- a `[GridAdapter<T>]`'s `LoadAsync(repository, options)`: a DevExpress request's filter tree, sort and page, read
  through the same `PageAsync`, with a sort key compiled for each column the adapter sorts on. `Skip` must be a
  multiple of a positive `Take` (`GridFilterRejection.NotAPage` otherwise). Its `Apply(IQueryable)` is EF Core's;
- the caches (`Pragmatic.Persistence.Caching`): a `[Lookup]` entity's cache, preloaded and reloaded after a committed
  write, and a `[Cacheable]` query read through its cache, by one rule. The stack comes from the query's category,
  the key is partitioned by tenant, filter mode and lifted filters, and a failure is never cached. An answer is the
  caller's own when the entity declares an owner, access scopes or a permission-based `[VisibleWhen]`, or the query
  joins. EF Core decides that from the query's expression; the engines decide it from the declaration;
- a `[TemporalRelation]`'s constraints (`MaxActive`, no overlap), which a create mutation checks against the records already written,
  through the repository's specifications; with `MaxActive = 1` the schema's partial unique index on the parent key too, left out
  on MySQL and Oracle (`PRAG3039`);
- a query derived from a specification (`[Query]` on a static member returning `Specification<T>`), with its route
  when the specification declares one: the specification is its filter, and the specification's parameters are its
  inputs. A declared query's own `Specification<T>` property is ANDed into its filters the same way;
- the traits (`[HasComments]`, `[HasNotes]`, `[HasTags]`, `[HasAttachments]`) with their actions and the
  attachments' purge;
- the bulk operations of `IBulkRepository<T>`, compiled at the call site, and the interface registered for every
  entity, as on EF Core;
- privacy's erasure and access over the entities the engine persists;
- an owned type (`[Owned]`, a `[ValueObject]` of several members, an identity record such as `LocalIdentity`, with
  the members of its base classes) is stored with its entity: as `{Property}_{Member}` columns on the Sql engine,
  as on EF Core, and as a nested document on the documents engine. A query can compare one of its members, and
  the generated `{User}.LocalIdentityStore` signs a user in through it on every engine;
- `[ConcurrencyAware]`: a stale write is a `PersistenceRuleViolationException` whose error is a
  `ConcurrencyError`, as on EF Core.

## What is different

| | Sql engine | Documents engine |
|---|---|---|
| `IReadRepository<T>.Query()` | not served (an `IQueryable` is EF Core's surface): write the chain on `SqlSession.Query<T>()`, or declare the read | not served: write the chain on `DocSession.Query<T>()`, or a specification |
| Extensions over `IQueryable` (hierarchy, temporal) | EF Core's only | EF Core's only |
| An entity hierarchy (`[Inheritance(InheritanceStrategy.Tph)]`) | one table with the discriminator column, as EF Core's: the derived types' columns nullable, a read through the root builds each row's own type, a derived type's private setters written through accessors | not supported yet (#539): each derived type is a collection of its own, and the root does not read them |
| A save | one batch in one transaction | one MongoDB transaction where the server runs them (a replica set); on a standalone server and on Cosmos DB the documents are written one by one, and a failure leaves the earlier ones written |
| `[LoadEntity(Include = …)]` | compiled; a load the engine cannot compile is `PRAG3036` | not supported: `PRAG3111` |
| A mutation that writes navigations | references one-to-one: `PRAG3037`; collections and `[LinkIds]` are tracked | `PRAG3112` |
| A declared query whose result is a `[QueryView]` with `[GroupBy]` and aggregates | the view's grouping in the statement (GROUP BY), after the query's filters | the matched documents grouped and aggregated in .NET; a key reached through a navigation is refused. On both: not ordered by the query's sorts nor paged, and a `[From]` member that is not a key is refused |
| A declared query with `[Join<T>(ForeignKey = …)]` | a JOIN or LEFT JOIN on the two keys after the query's filters and sorts, the joined entity's filters in its ON clause | the joined documents read by the keys of the matched ones, through the session's filters; on `Inner` a document whose joined one is not found is dropped, on `Left` it reads the property's default. The target key must be the document's key. On both: one join, not paged, read by name (a property named `{Alias}{Field}`, or the field's own name), and a value-type property of a left join must be nullable; a join through a navigation (`Via`) is refused |
| A chain's `LeftJoin`, `RightJoin` or `FullJoin` | a LEFT, RIGHT or FULL JOIN; MySQL has no FULL JOIN, so there it is the LEFT JOIN's rows, then the RIGHT JOIN's without an outer row, as `UNION ALL` | MongoDB: one `aggregate` with a `$lookup`, the documents without a match kept, a `FullJoin`'s other side added by `$unionWith`; Cosmos DB: both sides read and joined in .NET. The result is a new object of the two sides' fields, built by the generator, which reads the side that may be missing as null; a `RightJoin` and a `FullJoin` take no ordering. On both: a value member of the side that may be missing must be cast to its nullable type (`(int?)c.Count`) |
| A `[Projectable]` member of an entity with a grid adapter | not a field of the grid: a filter or sort on it is refused as an unknown field, and `PRAG3034` names it | the same, and `PRAG3109` names it |
| A `[Projectable]` member read by a declared projection | its body computed in .NET from the columns it reads, which the statement selects; a body that reads anything but the entity's own columns is refused | its body run in the projection over the fields it names |
| A declared query with `MapInMemory = true` | the entities read with an `Include` of each navigation the result's `Selector` reads (`[EagerLoad]`, `[MapProperty("Nav.Field")]`), then the Selector | the page's documents read whole, each such navigation set to the related document found by its key, then the Selector; a document whose required related one is missing or hidden is left out, as an INNER JOIN leaves it. One navigation deep on both |
| `IBulkRepository<T>.UpsertByLogicKeyAsync` | the row read by the key through the shape's `By{Key}` specification, with the caller's filters, then inserted or updated in one transaction; EF Core writes one statement on the key's unique index. A row another filter hides (an owner's, a scope's) is not read here, and the insert is refused by the unique index | the same, on the document |
| A many-to-one on the target's logic key (`ToLogicKey = true`) | the foreign key and the joins on the code, as EF Core's `HasPrincipalKey`; a chain translated at run time does not reach it (it refuses a Pragmatic entity it joins) | the code stored and indexed, with no constraint; a query mapped in memory that reads the navigation is `PRAG3108` |
| The principal side of a one-to-one (`IsPrincipal = true`) | a LEFT JOIN on the dependent's key, in an include, a projection or a predicate; a chain translated at run time does not follow it | no navigation, as for any relation |
| A LINQ operator the engine cannot translate | `PRAG3001` at the call site | `PRAG3101` at the call site |

A chain the generator did not see (written in another assembly, or reached by reflection) has no plan, and its
call throws `NotSupportedException` naming why. The engines' diagnostics are `PRAG3000`–`PRAG3099` (Sql) and
`PRAG3100`–`PRAG3199` (documents), listed in the repository's diagnostics reference.

### A double where the model has a decimal

The documents engine writes a `decimal` as a `Decimal128` and reads it back exactly. A `double` reaches a
`decimal` member in two cases, and it is read as the decimal its shortest round-trip text spells: `19.99`, not
`19.989999999999998436805981328`. The cast that read it before gave a different decimal on .NET 10 and on .NET 11.

- **A document written by another program** that stores the number as a `double`.
- **An aggregate the server returns as a `double`**, read into a `decimal` result (`Max`, `Min`, `Sum`, and a
  group's `Average`). MongoDB returns:
  - **`$sum`**: the widest type among the values, in the order int → long → double → decimal. Over a field the
    engine wrote as `decimal`, a decimal. As soon as one document stores a `double`, the sum is a `double`, unless
    another one stores a decimal.
  - **`$avg`**: a `double`, unless at least one value is a decimal.
  - **`$min` and `$max`**: one of the stored values, with its own type. They are a `double` when the chosen
    document stores one.

  The sources are [`$sum`](https://www.mongodb.com/docs/manual/reference/operator/aggregation/sum/),
  [`$avg`](https://www.mongodb.com/docs/manual/reference/operator/aggregation/avg/) and
  [`$min`](https://www.mongodb.com/docs/manual/reference/operator/aggregation/min/).

On Azure Cosmos DB a number is JSON, and it is read with `GetDecimal()`.

### A key known only at runtime in a JSON column

The Sql engine reads a key of a JSON column that the code knows only at runtime (a custom field's id), in a chain
the generator compiles and in one built at runtime:

- `x.Doc.RootElement.GetProperty(key)…` on a `[Convert<SqlJsonDocument>]` column, chained, ending in `GetString`,
  `GetInt32`, `GetInt64`, `GetDecimal`, `GetDouble`, `GetBoolean`, `GetDateTime`, `GetDateTimeOffset` or `GetGuid`.
  The getter decides the cast, so a comparison and an ordering are typed.
- `x.Labels[key]` and `x.Labels.ContainsKey(key)` on a `Dictionary<string, T>` column mapped by
  `[Convert<SqlJson<…>>]`. `TryGetValue` cannot be written in an expression tree (an `out` argument).
- A grid: `ShapeAsync` accepts a field `Doc.key` on a member it exposes as a JSON column. Its kind is the one
  `SqlShape.JsonKinds` declares for the field. Without a declaration a filter compares as its value (a number as a
  decimal, `true`/`false` as a boolean, otherwise text), and a sort is by text.

The key is a parameter, compared by equality and never written into the statement. A constant key that is a plain
name (letters, digits, underscores) is the literal path a typed member uses.

**A key the row does not hold is NULL.** It compares false, `== null` finds it, and a projection of it into a
non-nullable type throws. In memory, `GetProperty` throws instead.

On Oracle the path of `JSON_VALUE`, `JSON_QUERY` and `JSON_EXISTS` is a literal, and a bound one is refused
(`ORA-40454`). The key is a path variable instead: `JSON_VALUE(c, '$[$k]' PASSING :p0 AS "k")` reads the member
whose key is the value passed, whatever its characters, and costs what the literal path costs (measured on Oracle
23ai, #1147). EF Core's side is #1135.

### Custom fields on the documents engine

`[HasCustomFields]` (#1149) works on the documents engine as on the other two: every save judges the values
against the tenant's definitions before anything is written, a read leaves out what the caller may not read, and
a grid filters and sorts on `customFields.<id>`.

- **Stored as native values.** On MongoDB, `CustomFields` is a subdocument: a string, a number (a `Decimal128`, or
  a `double` past what one holds), a boolean, a subdocument for a `TranslatedText`. A `Date` stays its `yyyy-MM-dd`
  text, which orders as the calendar does. So `CustomFields.weight >= 7` compares numbers, and a text stored
  under the same key is not one of them. On Cosmos DB the values are the JSON they came as.
- **The key is a field's name.** A document query has no parameter for a field's name, so the grid's key is put
  in the path where the query is written (`CustomFields.<id>` on MongoDB). Before that it is checked as one
  field's name: a key that is empty, starts with `$`, or holds a `.`, a quote, a backslash or a control
  character is refused. On Cosmos DB a filter reads the key as a parameter (`c["CustomFields"][@p0]`), and an
  ordering writes it into the path (`c["CustomFields"]["weight"]`) after the same check.
- **A row without the field** reads null: a filter on a value leaves it out, and `== null` finds it. On MongoDB
  a sort puts it first, ascending.
- **One wildcard index.** The schema gives MongoDB `IX_<Collection>_CustomFields_Wildcard` on `CustomFields.$**`,
  which covers every key a tenant defines. Measured on 3,000 documents of one tenant, one grid page of 50 (the
  tenant, the live documents, a number at a key, sorted by it): the server examines **50** documents with the
  index and **3,000** without it (a `$natural` hint), in
  `ACustomFieldGridPageUsesTheWildcardIndexTests`. The time at that size is noise (2 ms against 1 ms on a local
  container): the count is the measure that holds as the collection grows. Cosmos DB's automatic policy
  indexes every path already, so its schema adds nothing.

On Cosmos DB this is **not tested against a server**: the host tests run on MongoDB, and what follows is read
from Cosmos DB's documentation, not measured.

- A parameter inside the bracket path of a filter (`c["CustomFields"][@p0]`) is how the engine reads the key.
- An `ORDER BY` on more than one path needs a composite index, and one cannot be declared for a key chosen at
  run time: a grid sorted on a custom field and another column may be refused by the server.
- A document without the sorted property may be left out of an ordered page, depending on the container's
  indexing policy.

### A Pragmatic entity on the runtime path

A chain typed `IQueryable<T>` over a Pragmatic entity reads the caller's rows, as the compiled chain does. The
generator compiles the entity's filter families into its map: the tenant, the owner and the scopes, `[VisibleBy]`,
the temporal window, the soft delete, and each `[VisibleWhen]` rule in its own slot. The runtime path puts them in
the statement it builds. The session's caller then decides, per execution, which of them hold. A mode, a lifted
rule and `Raw` lift there what they lift on the compiled chain, and the caller's values (tenant, user, scopes,
instant) are parameters. This is what a report query (`[EnableReportQueries]`) runs on the Sql engine.

A navigation the chain reads through (`r.Property.Country`) joins its target with the target's live rows, its
tenancy and its rules, as the compiled chain's join does. The target's owner and scopes do not apply there, as on
EF Core. The target's slots follow the root's in the same statement, so a mode lifts the tenant on the join too.

A Pragmatic entity reached through an include, an explicit `Join`, a subquery or a set operation of a runtime chain
is still refused, with a message that says so: its rows would be read unfiltered. Write that chain on
`session.Query<T>()`, whose plan carries every entity's families.

### A Select on a queryable handed over from another layer

A chain typed `IQueryable<T>` is translated at runtime from its expression tree. Its `Select` into a type the
generator did not register used to be refused ("needs it declared"). That covered an anonymous type, and a DTO
without `[MapFrom<T>]`. Now the generator also reads `Queryable.Select(o => new { … })` written on any
`IQueryable` of an entity, even one another layer handed over. It translates the lambda as it translates a
compiled chain's, and registers the columns, the joins and the row reader for **that lambda**. The runtime path
finds them when the lambda reaches it, so the statement and the rows are the compiled chain's. That includes:

- a navigation two hops away (`l.Order.Customer.Name`), each join with its target's rules;
- a computed or conditional member;
- a collection's `Count`, and an aggregate with a selector (`o.Lines.Sum(l => l.Quantity * l.UnitPrice)`);
- a list of one column (`o.Lines.Select(l => l.Sku).ToList()`), read as the dialect's array or JSON array, in no
  promised order. Its element is a `string`, an `int`, a `long` or a `Guid`; a list of objects needs a DTO with
  `[MapFrom<T>]`, whose nested collection is read by a statement of its own.

After an anonymous `Select`, a `Where` and an `OrderBy`/`ThenBy` read each member as the expression it was projected
from, in the same statement, on both paths. A `GroupBy` there is compiled only: on the runtime path it is refused
with a message that says so, since each aggregate's generic method would have to be rebuilt over the entity.

What it does not register stays refused, with the same message:

- a lambda built at runtime (`Expression.Lambda`);
- a selector held in a variable;
- a projection that reads a captured value, or a function of one dialect.

A projection the compiled chain cannot translate either (`Sum` over a collection, a nested collection) is `PRAG3002`
where it is written.

A chain over another root inside a runtime lambda is a subquery of the statement, as in a compiled chain. It works
whether the other root is written there (`session.Query<Order>()`) or handed over as an `IQueryable` of an entity
(`orders.Any(o => o.CustomerId == c.Id)`). The handed-over chain's own steps come first, then the ones written in the
lambda. Inside it the engine reads `Where`, and a `Select` of one column for `Contains`. The chain ends in `Any`,
`All`, `Count`, `Min`, `Max`, `Sum`, `Average` or `Contains`. Such a chain is translated on every call: the plan
cache keys a chain by its tree, and the handed-over queryable's steps are not in the tree.

A lambda invoked inside the tree (`Expression.Invoke(open, row)`, the usual way to combine predicates built at
runtime) is read as its body, written in place.

Joins, groups, `SelectMany` and the set operations run on the runtime path too, rendered as the compiled chain
renders them. The other chain may be written in place or handed over as an `IQueryable` of an entity.

- `Join`, `LeftJoin` and `RightJoin` read the other chain's `Where` into the ON clause, with its entity's rules. A
  key may be composite. After the join come `Where`, `OrderBy`/`ThenBy`, `Skip`, `Take` and `Distinct` over the
  result's members.
- `SelectMany` flattens a collection navigation (`c => c.Orders`), and a LEFT join with `.DefaultIfEmpty()`. A
  `GroupJoin` flattened by the `SelectMany` right after it (`x => x.Group.DefaultIfEmpty()`) is the LEFT join.
- `GroupBy` groups on a column or on an anonymous object or a tuple of them, through the row's navigations. A
  `Where` on the groups is the HAVING. The groups are read through a `Select` of `g.Key` and the group's `Count`,
  `Sum`, `Min`, `Max` and `Average`, as rows.
- `Union`, `Concat`, `Intersect` and `Except` combine chains of one entity that filter with `Where`. Ordering,
  paging and `Distinct` come after them, over the entity's columns. On the compiled chain the members may also
  start at different entities, when each projects the same members in the same order
  (`customers.Select(c => c.Email).Union(lines.Select(l => l.Sku))`); each member reads its own table with its own
  rules. The runtime path reads the entity's rows after a set operation, so two entities are refused there.
  On SQL Server the text columns of the members must share a collation, or the database refuses the `UNION`.

The result selector of a join and the `Select` on groups are read by the generator where they are written, as any
runtime `Select` is. What the compiled chain makes a derived table stays refused here, with a message that says so:
an inner chain filtered through a navigation, or one that orders or pages. A `FullJoin` is refused too: `Queryable`
has none.

## The modules' tables

A module that keeps tables of its own (an outbox, the audit trail, the subject registry) has a package for the
engines beside its EF Core one. Reference it, and the boundary's generated `Add{Boundary}Persistence` and schema
include the module's part:

| Module | EF Core | Sql and documents | Enabled by |
|---|---|---|---|
| Event outbox | `Pragmatic.Events.EFCore` | `Pragmatic.Events.Engines` | `[EnableEventOutbox]` on the boundary |
| Messaging outbox | `Pragmatic.Messaging.EFCore` | `Pragmatic.Messaging.Engines` | `[EnableOutbox]` on the boundary |
| Saga store (`__SagaInstances`, `__SagaSteps`) | `Pragmatic.Messaging.EFCore` | `Pragmatic.Messaging.Engines` | `[EnableSagaPersistence]` on the boundary: its generated saga registration adds the repository of its engine; on MySQL and Oracle the active sagas' unique index is left out (`PRAG3038`) |
| Audit trail | `Pragmatic.Audit.EFCore` | `Pragmatic.Audit.Engines` | `[Audited]` on an entity |
| Notification records (`__Notifications`) | `Pragmatic.Notifications.EFCore` | `Pragmatic.Notifications.Engines` | `[StoresNotifications]` on the boundary: its generated registration adds the store of its engine |
| Durable job store (`__Jobs`, `__RecurringJobs`) | `Pragmatic.Jobs.EFCore` | `Pragmatic.Jobs.Engines` | `[EnableJobPersistence]` on the boundary: its generated registration hands its session to the store, and the host chooses the store (`jobs.UseSqlPersistence()`, `jobs.UseDocumentsPersistence()`) |
| Subject registry | `Pragmatic.Privacy.EFCore` | `Pragmatic.Privacy.Engines` | `[DataSubject]` on an entity |
| Per-subject keys (`__SubjectKeys`) | `Pragmatic.Cryptography.EFCore` | `Pragmatic.Cryptography.Engines` | `[DataSubject]` on an entity, beside the registry |
| Roles, permissions and assignments | `Pragmatic.Authorization.Management.EFCore` | `Pragmatic.Authorization.Management.Engines` | `[UsePackage<AuthorizationManagementPackage, TBoundary>]` on a module: in that boundary's database |
| Users' profile data (`__UserData`) | `Pragmatic.Persistence.EFCore` | `Pragmatic.Persistence.UserData.Engines` | `[EnableUserData]` on the boundary: its generated registration adds the store of its engine ([User data](/modules/persistence/24-user-data/)) |
| Report queries (`__ReportQueries`) | `Pragmatic.Persistence.EFCore` | `Pragmatic.Persistence.ReportQueries.Engines` | `[EnableReportQueries]` on the boundary: its generated registration adds the store and the runner of its engine ([Report queries](/modules/persistence/25-report-queries/)) |

The tables are EF Core's, column for column, so a database written by both engines holds one outbox, one trail,
one registry and one set of keys. The audit trail and the subject registry are one per application, and the
keys go with the registry. The generated host registers each where it is, when one place holds it (an EF Core
database or an engine's boundary). When more than one place does, the host registers none and says so, and the
application names the one in `Program.cs`. The authorization management package's store is the importing
boundary's: its generated registration adds the store of its engine, and the import is `PRAG0469` when the
package of that engine is missing. Each module's README describes its engines section.

A `ProtectedValue` member is stored by both engines: on the Sql engine as a binary column, through
`Pragmatic.Cryptography.Engines` (PRAG3003 names the package when it is missing), on the documents engine as
Base64 text.

A `LocalizedString` member is stored by both engines as the JSON object of culture → text that EF Core's
converter writes (`LocalizedString.ToJson`), so one database holds the same text whichever persistence wrote it:
on the Sql engine as a text column, through `Pragmatic.Internationalization.Engines` (PRAG3003 names the package
when it is missing), on the documents engine as a text field.

A `DateOnly`, `TimeOnly` or `TimeSpan` member is stored by the documents engine in the Sql engine's portable
forms: a day as `yyyy-MM-dd` text, a time of day as `HH:mm:ss.fffffff` text, a duration as its 64-bit ticks.
Each sorts and compares as the value does, so a filter or an ordering on the field means what it means in .NET.
A list of them is not a document field yet.

A declared query's result reads a `[MapProperty]` path on the documents engine when the path names a field of
the document: one of its own, or a member of an embedded or owned field that is never null
(`[MapProperty("Placement.Floor")]`), or a field of the document a declared reference reaches
(`[MapProperty("Property.Name")]` over `[Relation.ManyToOne<Property>]`). A document keeps the relation as its key,
so the related documents are read by the keys of the page's documents, one read per navigation through the
session's filters, and a document whose related one is not found reads the property's default: null for a
reference or a nullable, as EF Core's left join gives it. A path through a navigation no relation declares, or on
past the related document's own field, is `PRAG3108`, naming it. A member the mapping converts is read as the
generated mapping reads it: the source field, then its `[MapConverter<T>]`'s `Convert`, or
`ToString(Format, CultureInfo.InvariantCulture)` for a `[MapProperty(Format = …)]` over a formattable value that is
never null (one that may be null is `PRAG3108`). The Sql engine does not apply them yet (#542).

A declared query's `[ComplexFilter]` is compiled by both engines: the filter object's members are composed as
its `[FilterDto<T>]` composes them for EF Core, a member that is not set filtering nothing, the members of a
`[FilterGroup(FilterLogic.Or)]` joined with OR, the rest with AND. A `Between` member refuses the query
(`PRAG3033` on the Sql engine, `PRAG3108` on the documents engine).

A text match in a chain or a specification (`Contains`, `StartsWith`, `EndsWith`) may name its comparison:
`StringComparison.Ordinal` is the match without one, and `OrdinalIgnoreCase` (or `InvariantCultureIgnoreCase`)
ignores case on both engines: `LOWER` on both sides on the Sql engine, a case-insensitive regex on MongoDB,
`CONTAINS(…, true)` and its kin on Cosmos DB. A culture's comparison is refused (`PRAG3031`, `PRAG3101`), naming
it. A database's own collation still decides the case of a match without one: SQL Server's and MySQL's defaults
ignore it.

`[GenerateHierarchy]` on an entity whose tree is a declared relation
(`[Relation.ManyToOne<Category>.WithNavigation("Parent", Required = false)]`) walks the parent key on the Sql
engine, whatever else the entity declares (`[Lookup]` included). A reference to a `[Lookup]` entity has its key and
no navigation member; the Sql engine's schema still gives that key the index and the foreign key EF Core gives it.

## Known limits

[What the engines cover](/modules/persistence/22-engine-coverage/) lists every part of the Showcase left out on each engine, sorted by the kind of gap,
with the test counts each engine runs. It is generated from the lists the gate checks.
