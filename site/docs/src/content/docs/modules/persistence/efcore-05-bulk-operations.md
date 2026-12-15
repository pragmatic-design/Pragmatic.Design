---
title: "Bulk Operations"
description: "`SaveChangesAsync()` is the right default for normal business writes, but it is a poor fit for large imports, wide updates, or provider-specific upsert flows."
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Persistence/docs/efcore/05-bulk-operations.md
sidebar:
  order: 28
---
## The Problem

`SaveChangesAsync()` is the right default for normal business writes, but it is a poor fit for large imports, wide updates, or provider-specific upsert flows.

For those cases, the generated repository exposes bulk methods that bypass normal change tracking and execute provider-specific SQL.

## Current API shape

Today, the generated concrete repository class is the primary entry point for bulk operations.

Typical methods on the generated repository:

```csharp
public Task<int> BulkUpdateAsync(
    ISpecification<TEntity> filter,
    Action<IBulkSetters<TEntity>> set,
    CancellationToken ct = default);

public Task<int> BulkDeleteAsync(
    ISpecification<TEntity> filter,
    CancellationToken ct = default);

public Task<int> BulkInsertAsync(
    IReadOnlyList<TEntity> entities,
    BulkInsertOptions? options = null,
    CancellationToken ct = default);

public Task<int> BulkUpsertAsync(
    IReadOnlyList<TEntity> entities,
    UpsertOptions? options = null,
    CancellationToken ct = default);

public Task<int> UpsertAsync(
    TEntity entity,
    UpsertMatch matchOn = UpsertMatch.PrimaryKey,
    CancellationToken ct = default);

public Task<int> UpsertByLogicKeyAsync(
    TEntity entity,
    CancellationToken ct = default);
```

These methods are generated onto the concrete repository (on **every** entity, not only some). The
update, the delete, the overloads of insert and upsert without options and `UpsertByLogicKeyAsync` are
also `IBulkRepository<TEntity>` (`Pragmatic.Persistence.Repository`), which the repository implements,
which does not name EF Core, and which the host registers for every entity, as it registers
`IRepository<TEntity>`: an action or a service injects it. The setters are
`IBulkSetters<TEntity>`, written as a chain of `SetProperty` calls as with EF Core: a constant or
captured value, or a value computed on the row. The options of insert and upsert, and `UpsertAsync`,
are EF Core's, and only the concrete repository has them; an action cannot inject that type (a field
of it is PRAG0419), so they are for a service written against EF Core. The filter parameter is
`ISpecification<TEntity>`; `Spec<T>.Where(...)` returns a `Specification<T>`, which implements it.

## Usage examples

### Bulk update

```csharp
await products.BulkUpdateAsync(
    Spec<Product>.Where(p => p.CategoryId == categoryId),
    setters => setters.SetProperty(p => p.Price, p => p.Price * 1.1m),
    ct);
```

### Bulk delete

```csharp
await orders.BulkDeleteAsync(
    Spec<Order>.Where(o => o.CreatedAt < cutoffDate),
    ct);
```

If the entity uses `[SoftDelete]`, the generated repository performs a soft-delete update rather than a physical delete.

### Bulk insert

```csharp
await products.BulkInsertAsync(
    importedProducts,
    new BulkInsertOptions { BatchSize = 1000, CommandTimeout = 60 },
    ct);
```

### Bulk upsert

```csharp
await products.BulkUpsertAsync(
    externalProducts,
    new UpsertOptions { MatchOn = UpsertMatch.LogicKey },
    ct);
```

### Upsert by the domain key

> Not in 1.0.0-alpha.6.

`UpsertByLogicKeyAsync` creates the row, or updates the one with the entity's `[LogicKey]`. It is the
form an operation uses, because it goes through the interface:

```csharp
[DomainAction]
public partial class UpsertAmenityByNameAction : DomainAction<int>
{
    private IBulkRepository<Amenity> _amenities = null!;

    public required string Name { get; init; }

    public override async Task<Result<int, IError>> Execute(CancellationToken ct = default)
    {
        var amenity = Amenity.Create(AmenityCategory.Spa);
        amenity.SetName(Name);
        return await _amenities.UpsertByLogicKeyAsync(amenity, ct);
    }
}
```

The row is matched on the unique index that holds the key, and an update keeps the primary key the row
already has. For a tenant entity the key is unique per tenant, so the index is `(TenantId, key)` and the
match is the current tenant's row; for a `[SoftDelete]` entity the index leaves the deleted rows out, and
a deleted row with the same key is left as it is while a new one is inserted. EF Core writes it as one
statement on that index, its predicate included (`ON CONFLICT (…) WHERE …`, or a `MERGE` over the rows the
index holds); the Sql and documents engines read the row by the key, with the caller's filters, then
insert or update it in one transaction ([engines](/modules/persistence/21-engines/)).

On an entity without a `[LogicKey]` there is nothing to match on: the call is refused at build with
`PRAG0689`, and a call the analyzer did not see (through a type parameter) throws `NotSupportedException`.

## Bulk descriptor generation

The generator emits a zero-reflection `BulkEntityDescriptor<TEntity>` inside the generated repository class:

```csharp
private static readonly BulkEntityDescriptor<Order> _bulkDescriptor = new()
{
    Columns =
    [
        ("PersistenceId", BulkColumnRole.Key),
        ("OrderNumber", BulkColumnRole.LogicKey),
        ("Total", BulkColumnRole.Regular),
        ("CreatedAt", BulkColumnRole.InsertOnly),
        ("UpdatedAt", BulkColumnRole.UpdateOnly)
    ],
    ReadValue = static (entity, prop) => prop switch
    {
        "PersistenceId" => (object?)entity.PersistenceId,
        "OrderNumber" => (object?)entity.OrderNumber,
        "Total" => (object?)entity.Total,
        _ => null
    }
};
```

That descriptor is what allows bulk operations to avoid runtime reflection.

It names every column the generator knows the entity maps, not only the properties the entity declares: the
`PersistenceId` key, the audit and soft-delete columns, the owner and the access scopes, the foreign keys a relation
generates, and one column per member of a `[ValueObject]` (`"Support.Email"`). Values go out as the entity holds
them; the executor converts each one with the converter EF Core's model gives its column, so an enum is written as
its number, an option set as its key and a list as its JSON, as a tracked save would write them.

On the first bulk write of an entity type the executor holds the descriptor to the table EF Core maps. A column EF
Core would write and the descriptor does not name (an owned type, a TPH discriminator, a foreign key EF Core keeps
as a shadow property) is refused with an `InvalidOperationException` naming it, before any row is written, rather
than written without it. Write those rows through the unit of work.

## Column roles

| Role | Insert | Upsert update | Typical properties |
|------|--------|---------------|--------------------|
| `Key` | Yes | No | `PersistenceId` |
| `LogicKey` | Yes | Match-only | `Sku`, `OrderNumber` |
| `Regular` | Yes | Yes | Business data columns |
| `InsertOnly` | Yes | No | `CreatedAt`, `CreatedBy` |
| `UpdateOnly` | No | Yes | `UpdatedAt`, `UpdatedBy` |
| `SoftDelete` | Yes | No | `IsDeleted`, `DeletedAt`, `DeletedBy` |
| `Computed` | No | No | concurrency/computed columns |

## Provider-specific SQL

| Provider | Insert | Upsert |
|----------|--------|--------|
| SQL Server | multi-row `INSERT` | `MERGE` |
| PostgreSQL | multi-row `INSERT` | `INSERT ... ON CONFLICT DO UPDATE` |
| SQLite | multi-row `INSERT` | `INSERT ... ON CONFLICT DO UPDATE` |

An upsert on the logic key matches on the columns of the unique index EF Core's model has for it, and
repeats that index's `HasFilter` when it is partial: PostgreSQL and SQLite infer a partial index only from
a conflict target that carries its predicate, and SQL Server's `MERGE` runs on a CTE over the rows the
index holds. An upsert on the primary key matches on the key.

Keep provider-specific behavior covered by targeted tests, especially around upsert semantics.

## When to use bulk vs normal SaveChanges

| Scenario | Recommended path |
|----------|------------------|
| 1-10 tracked entities in a normal business workflow | `Add` / `Update` / `Remove` plus `SaveChangesAsync` |
| Large import or sync job | `BulkInsertAsync` / `BulkUpsertAsync` |
| Wide update by predicate | `BulkUpdateAsync` |
| Wide delete by predicate | `BulkDeleteAsync` |
| Change tracking, domain hooks, normal aggregate behavior | Normal repository plus `IUnitOfWork` |

## Important caveats

- Bulk operations bypass EF Core change tracking.
- Interceptors do not run in the same way they do for normal tracked writes.
- Audit/soft-delete metadata is handled by the generated bulk descriptor and bulk executor, not by normal tracked-save behavior.
- The tenant interceptor does not run: the generated repository gives a tenant entity the current tenant before the write,
  overwriting any other, as the interceptor would.

## An expected conflict in the log

An insert that breaks a unique index, through the unit of work, fails with the database's exception, which
the framework maps to a conflict (`409`, `DB_CONFLICT`). Before the application sees it, EF Core has logged
the failure itself: the `SaveChangesFailed` event, in the `Microsoft.EntityFrameworkCore.Update` category,
at error level. Where that conflict is expected (two requests racing to create the same key, and the
loser told so), the entry is noise. Raise that category's minimum level in the host's configuration:

```json
{
  "Logging": {
    "LogLevel": {
      "Microsoft.EntityFrameworkCore.Update": "Critical"
    }
  }
}
```

The setting is per category, not per event: every failed save goes unlogged by EF Core, the expected
and the unexpected. The exception still reaches the application, which logs and maps what it does not
handle. An upsert by the logic key does not need it: the statement resolves the conflict, and no
exception is raised.

## Related guides

- [Repository Implementation](/modules/persistence/efcore-02-repository-implementation/)
- [Testing Generated Persistence](/modules/persistence/efcore-07-testing-generated-persistence/)
- [Migration Patterns](/modules/persistence/efcore-08-migration-patterns/)
