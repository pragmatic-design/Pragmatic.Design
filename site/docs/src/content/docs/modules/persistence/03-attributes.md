---
title: "Entity Attributes"
description: "Each attribute you place on an entity tells the source generator to produce specific infrastructure code. This page explains the **problem** each attribute solv"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Persistence/docs/03-attributes.md
sidebar:
  order: 4
---
Each attribute you place on an entity tells the source generator to produce specific infrastructure code. This page explains the **problem** each attribute solves, what it **generates**, and **when** to use it.

---

## `[Auditable]`

### Problem

You need to know who created or modified a record and when. This is required for compliance (GDPR, SOX), debugging production issues, and building audit trails. Writing these fields manually on every entity is tedious and easy to forget.

### Solution

Add `[Auditable]` to your entity. The source generator adds four properties and the `IAuditable` interface:

```csharp
// ═══ What YOU write ═══
[Entity]
[Auditable]
public partial class Order : IEntity
{
    public string OrderNumber { get; private set; } = "";
}
```

```csharp
// ═══ What the SG generates ═══
public partial class Order : IAuditable
{
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
```

### How the values are set

The audit fields are **not** set by your code: they are populated automatically by the `AuditingInterceptor` in `Pragmatic.Persistence.EFCore`:

| When | CreatedAt | CreatedBy | UpdatedAt | UpdatedBy |
|------|-----------|-----------|-----------|-----------|
| Entity is first saved | Set to `now` | Set from `ICurrentUser` | Set to `now` | Set from `ICurrentUser` |
| Entity is updated | Preserved | Preserved | Updated to `now` | Updated from `ICurrentUser` |

If `ICurrentUser` is not registered in DI, the `*By` fields remain `null`.

---

## `[Audited]`

### Problem

`[Auditable]` stamps *who/when* on the row itself, but it only tells you the **last** change. For
compliance and troubleshooting you often need the full **history** of changes (an append-only log of
what happened, by whom, when) without converting the model to event sourcing.

### Solution

Mark the entity `[Audited]`. The source generator makes it implement `IAuditedEntity`, and the
`AuditLogInterceptor` (auto-registered in the boundary's DbContext) writes one append-only row to the
`__AuditLog` table for **every** insert, update and delete, **in the same transaction** as the change,
so the trail can never diverge from what was persisted.

```csharp
[Entity]
[Audited]
public partial class Amenity : IEntity
{
    public string Name { get; private set; } = "";
}
```

Each `AuditLogEntry` captures: `EntityType`, `EntityId`, `Action` (`Created`/`Updated`/`Deleted`),
`UserId` (from `ICurrentUser`), `OccurredAt` (UTC), and `CorrelationId` (the ambient W3C trace id).

### What happens automatically

- The `__AuditLog` table is emitted into the migration schema (SchemaMetadata) **and** mapped in the
  boundary DbContext; the two stay in sync (dual-source).
- The `AuditLogInterceptor` is registered for any boundary that owns at least one `[Audited]` entity.

### Member by member: `[AuditHistory]`

> Not in 1.0.0-alpha.7.

The trail says that a record changed. An `[Audited]` entity's history also says **which members**
changed, from what to what: every write records one row per changed member in `__AuditFieldChanges`,
in the same save, on EF Core and on both engines. The rows sit outside the trail's hash chain, so a
value can be redacted without breaking it; the trail's entry carries a hash of its rows, so a row
cannot be changed or dropped unseen.

Every scalar member is recorded in full unless it says otherwise:

```csharp
[Entity]
[Audited]
public partial class Amenity : IEntity
{
    public string Name { get; private set; } = "";               // old and new value

    [AuditHistory(ReadPermission = "catalog.amenity.read-category-history")]
    public AmenityCategory Category { get; private set; }        // values only for that permission

    [AuditHistory(AuditValue.ChangedOnly)]
    public string IconName { get; private set; } = "";           // "it changed", no value

    [AuditHistory(AuditValue.Omitted)]
    public DateTimeOffset LastSeen { get; private set; }         // not recorded
}
```

- **Reading it.** `GET /api/{boundary}/{entities}/{id}/history` (here `/api/catalog/amenities/{id}/history`),
  behind the entity's read permission, pages the changes newest first and filters them by `member`,
  `from` and `until`. The record is read first, through its repository: a record the caller cannot see,
  in another tenant or outside their scope, answers **404**. A deleted record's history still reads. From
  code, `Amenity.ReadHistoryAsync(services, id, query)`.
- **A member's permission.** A caller without it reads that the member changed, with `valuesHidden` and
  no values.
- **Personal data.** A `[PersonalData]` member is recorded like any other, and the subject's erasure
  redacts its values in the history; the erasure's own write records them as `Redacted`.
- **What is recorded.** Scalars: strings, numbers, booleans, enums, dates and times, `Guid`, and the
  foreign keys of relations. Collections, owned and value objects and navigations are not;
  `[AuditHistory]` on one of them, or on an entity that is not `[Audited]`, is `PRAG0758`.

**`[Audited]` vs `[Auditable]`**: `[Auditable]` = last-change stamp on the row; `[Audited]` = full
append-only change log in a separate table ("event-sourcing-light"). They compose: use both when you
want both the current stamp and the history.

---

## `[ValueObject]`

### Problem

Value objects (Money, Address, ContactInfo…) have no identity and are compared by value. Hand-writing
equality, validated construction, and the EF mapping for every one is boilerplate.

### Solution

Mark the value object `[ValueObject]` (a `partial record` with a `private static Validate`). The SG
generates `Create(...)` and `CreateUnsafe(...)`, and **`Create` mirrors whatever `Validate` returns**:
return the value object and `Create` returns it; return `Result<T, ValidationError>` and so does
`Create`. The example below takes the first form. When the VO is
used as an **entity property**, the SG also maps it as an EF Core **complex type**, flattening it into
`{Property}_{Sub}` columns in both the entity configuration **and** the migration schema (dual-source).

```csharp
[ValueObject]
public partial record ContactInfo
{
    public ContactInfo(string email, string phone) { Email = email; Phone = phone; }
    public string Email { get; init; } = "";   // init (not get-only) so EF binds the complex type
    public string Phone { get; init; } = "";
    private static ContactInfo Validate(string email, string phone) => new(email, phone);
}

[Entity]
public partial class Amenity : IEntity
{
    public ContactInfo Support { get; private set; } = new("", "");  // → Support_Email, Support_Phone
}
```

> ⚠️ VO sub-properties must be `init`/settable: EF Core needs to bind the constructor parameters to
> mapped properties; get-only properties are not mapped and the complex type fails to materialize.

---

## `[SoftDelete]`

### Problem

Deleting data from a database is irreversible. In many applications, you need the ability to "delete" records while keeping them in the database, for recovery, compliance, or referential integrity.

**Hard delete**: `DELETE FROM Orders WHERE Id = @id`; data is gone forever.
**Soft delete**: `UPDATE Orders SET IsDeleted = 1 WHERE Id = @id`; data is hidden but recoverable.

### Solution

Add `[SoftDelete]` to your entity:

```csharp
// ═══ What YOU write ═══
[Entity]
[SoftDelete]
public partial class Customer : IEntity
{
    public string Name { get; private set; } = "";
}
```

```csharp
// ═══ What the SG generates ═══
public partial class Customer : ISoftDelete
{
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
}
```

### What happens automatically

1. **Query filtering**: a nested `Customer.SoftDeleteFilter` is generated and registered, with priority 100 so it runs before the others. Every generated read path excludes rows where `IsDeleted == true`; you see them only by asking.

2. **Repository `Remove()`**: when you call `repository.Remove(customer)`, it performs a soft-delete (sets `IsDeleted = true`) instead of a physical DELETE.

3. **Cascade** (optional): with `[SoftDelete(Cascade = true)]`, soft-deleting a parent also soft-deletes its children:

```csharp
[Entity]
[SoftDelete(Cascade = true)]           // Deleting a Property also soft-deletes its RoomTypes
[Relation.OneToMany<RoomType>]
public partial class Property { /* ... */ }
```

### Bypassing the filter

Sometimes you need to see deleted records (e.g., an admin "recycle bin"):

```csharp
using (filterToggle.Disable<Customer.SoftDeleteFilter>())
{
    var allCustomers = await repo.Query().ToListAsync(ct);  // includes deleted
}
```

⚠️ `IgnoreQueryFilters()` does **not** do this. It removes EF Core's own named filter (the safety net
for code that queries the `DbSet` directly), while the Pragmatic filter is a `Where` the repository
applies on top. Use the toggle above, or `Query(QueryStrategy.Raw)`.

See [Query Filters](/modules/persistence/07-query-filters/) for full details on the filter toggle mechanism.

### A recycle bin: `[RecycleBin]`

> Not in 1.0.0-alpha.7.

A bin across the entities of a boundary is generated, not written. Put `[RecycleBin]` on the
`[Boundary]` class:

```csharp
[Boundary]
[RecycleBin(RetentionDays = 30)]
public partial class CatalogBoundary;
```

Every `[SoftDelete]` entity of the boundary is in it, and two routes are mapped:

| Route | Answers |
|---|---|
| `GET /api/{boundary}/recycle-bin` | the deleted rows, newest first: `type`, `id`, `name`, `deletedBy`, `deletedAt`, `restorable`. Optional `type`, `from` (inclusive), `to` (exclusive), `page`, `pageSize` (20 by default, 200 at most) |
| `POST /api/{boundary}/recycle-bin/{type}/{id}/restore` | **204**, having run the type's own restore |

- **What a caller sees** is what they may read: a type is listed only to a caller holding its read
  permission, and one holding none of them is refused. The bin lifts the soft delete and nothing else,
  so the tenant filter still applies.
- **A row deleted with its parent is not listed**: restoring the parent is what brings it back.
- **The restore is the type's own**, the scaffolded one of its `[Resource]` or a hand-written
  `MutationMode.Restore`, so it asks for that type's `{entity}.restore` permission and refuses what it
  refuses (a parent still deleted, a unique value taken since). An entity with no restore is listed with
  `restorable: false`, and `PRAG2613` names it at build.
- **The purge** is a recurring job, `PurgeCron` (`0 3 * * *` by default), that hard-deletes rows deleted
  more than `RetentionDays` ago, children before parents. A row something still points at stays until
  its referrer expires too. `RetentionDays = 0` purges nothing; `Pragmatic:RecycleBin:{Boundary}:RetentionDays`
  overrides the attribute without a rebuild. The job needs Pragmatic.Jobs: without it `PRAG2614` says
  the bin cannot purge.

Its limits, as built today: the rows are gathered and paged in memory, so a bin of many thousands of
rows is read whole for every page; a parent in another boundary is not seen, so its children are
listed; `name` is the key until an entity can declare a name of its own; and the join entity of a
many-to-many is not listed, since its row is a link rather than a record anyone looks for.

---

## `[Freezable]`

> Not in 1.0.0-alpha.7.

### Problem

An approved invoice, a signed contract or a closed case must not change afterwards. A check in each
mutation misses the paths nobody wrote it into: a patch, a delete, a nested write from the parent, a
comment added through a trait, a job writing through a repository.

### Solution

```csharp
// ═══ What YOU write ═══
[Entity]
[Freezable]
[Resource("amenities", Capabilities = ResourceCapabilities.All)]
public partial class Amenity : IEntity
{
    public string Name { get; set; } = "";

    [EditableWhenFrozen]               // still writable on a frozen record
    public string? IconName { get; set; }
}
```

```csharp
// ═══ What the SG generates ═══
public partial class Amenity : IFreezable
{
    public bool IsFrozen { get; set; }
    public DateTimeOffset? FrozenAt { get; set; }
    public string? FrozenBy { get; set; }
}
// permissions: catalog.amenity.freeze, catalog.amenity.unfreeze, catalog.amenity.write-frozen
// on a [Resource] with ResourceCapabilities.Freeze (in All):
//   POST /api/{boundary}/{segment}/{id}/freeze and /unfreeze, 200 with the read DTO
```

### What happens automatically

- **The refusal is the save's**, on every engine: EF Core's interceptor, and the Sql and documents
  engines' unit of work. A save that changes a frozen record, deletes it, or adds, changes or deletes a
  child frozen with it is refused whole with `FrozenRecordError` (`RECORD_FROZEN`, **409**), and writes
  nothing.
- **What freezes with the record**: the parts of its aggregate (`[PartOf<T>]`) and the children of its
  traits (comments, notes, attachments, tag links).
- **What stays writable**: the freeze itself (`IsFrozen`, `FrozenAt`, `FrozenBy`, which the save stamps),
  the audit and concurrency columns, and every member marked `[EditableWhenFrozen]`. `PRAG0691` reports
  the attribute on a type that is not `[Freezable]`.
- **The bypass**: a caller holding `{entity}.write-frozen` writes anyway, and the audit trail records the
  bypass (`AuditedChange.FrozenWriteBypassed`) in the save's transaction. A boundary without an audit
  trail has no bypass: the write is refused, since it would leave no trace.
- The generated patch leaves the three freeze members out: freezing goes through its own permissions.

Its limits, as built today: a set-based bulk write (`ExecuteUpdate`, `ExecuteDelete`) is not judged;
freezing a record and adding a child to it in the same save is refused; the purge of rows already
soft-deleted is not judged; a hand-written mutation that maps `IsFrozen` is not checked against the
freeze permission; the freeze routes are scaffolded only for a `[Resource]`; an `[EditableWhenFrozen]`
member declared on a derived type is not read (`PRAG0691` says so); and a parent hidden from the caller
by a filter counts as not frozen.

---

## `[HasCustomFields]`

> Not in 1.0.0-alpha.7.

### Problem

Each customer of the application wants a few fields of its own on a record (a floor, a cost centre, a
"fragile" flag) and no customer wants the others'. A column per request means a schema change per
tenant; a free-form JSON bag stores whatever a client sends and shows it to anyone who reads the row.

### Solution

```csharp
// ═══ What YOU write ═══
[HasCustomFields]
public partial class Property;
```

```csharp
// ═══ What the SG generates ═══
public partial class Property : IHasCustomFields
{
    public CustomFieldValues CustomFields { get; set; }   // one JSON column, keyed by field id
}
// once per boundary: the CatalogCustomFieldDefinition table, keyed by tenant, entity type and field id
// permissions: catalog.custom-fields.read, catalog.custom-fields.manage
// POST /api/catalog/custom-fields                       define a field
// PUT  /api/catalog/custom-fields/{definitionId}        change it
// GET  /api/catalog/custom-fields/{entityType}          the tenant's definitions
// GET  /api/catalog/custom-fields/{entityType}/form     the fields the caller may see, in order, for a form
```

A definition names its `kind` (`Text`, `TranslatedText`, `Number`, `Boolean`, `Choice`, `Date`,
`Link`), a label per culture, whether it is `required`, and optionally a `readPermission` and a
`writePermission`. A `Choice` takes its options inline or names an option set.

### What happens automatically

- **Every save is judged**, on EF Core, on the Sql engine and on the documents engine, whatever wrote
  the row: a field nobody
  defined in the caller's tenant, a value of the wrong kind (a `Link` is an absolute `http` or `https`
  address, a `Date` is `yyyy-MM-dd`), a missing required field, and an option that is unknown or
  retired are refused with `CustomFieldError` (`CUSTOM_FIELD_REFUSED`, **422**); a field the caller may
  not write is refused with **403**. Nothing is written.
- **A read leaves out what the caller may not read**: the generated query invoker filters the
  `CustomFields` of its result after the read. `PRAG0751` reports a result type whose `CustomFields`
  has no setter, since the read could not filter it.
- **A grid filters and sorts on a field** the caller may read, named `customFields.<id>` and typed by
  its definition: numbers compare as numbers, booleans as booleans, the other kinds as text, and a
  `Date` orders by its text, which is its calendar order. A row without the field reads `null`. The key
  is a parameter, never spliced into the SQL. A field the caller may not read, or that does not exist,
  is refused like any column the grid does not declare. See
  [Grid Filtering](/modules/persistence/10-grid-filtering/#a-custom-field-as-a-column).
- **On the documents engine** the values are a `CustomFields` subdocument of native values (a string, a
  number, a boolean; a `Date` stays its `yyyy-MM-dd` text), so a query compares a number with numbers.
  A document store has no parameter for a field's name, so the key is checked as one field's name
  where the query is written: an empty key, one with a `.`, a quote, a backslash or a control
  character, or one starting with `$`, is refused. MongoDB gets a wildcard index on
  `CustomFields.$**`, which the schema creates with the others; Cosmos DB's automatic policy indexes
  every path already. See [Engines](/modules/persistence/21-engines/#custom-fields-on-the-documents-engine).

Its limits, as built today: a set-based bulk write (`ExecuteUpdate`) is not judged; a
`TranslatedText` field cannot be filtered or sorted on; the PrimeNG adapter refuses custom fields; on
EF Core a grid reads a field only on PostgreSQL, SQL Server and SQLite; and on Cosmos DB the grid on a
custom field is not tested against a server (see [Engines](/modules/persistence/21-engines/#custom-fields-on-the-documents-engine)).

---

## `[HasDisplayName]`

> Not in 1.0.0-alpha.7.

### Problem

A record is shown by a name made of its own data and its neighbours': `A1 - Acme (2024)`, the order's
code and its customer's name. Each customer wants its own layout, in its own languages, and a
different one per kind of record. Composing the name in the application means loading every record
it names, and every record whose name reads a parent's, each time the layout or the parent changes.

### Solution

```csharp
// ═══ What YOU write ═══
[HasDisplayName("@Code @Name")]      // the pattern a tenant without its own gets, in the host's default language
[ClassifiedBy("CategoryId")]         // optional: the member whose value picks a category's pattern
public partial class Property;
```

```csharp
// ═══ What the SG generates ═══
public partial class Property : IHasDisplayName
{
    public LocalizedString DisplayName { get; set; }   // written by the database, never by a mutation
}
// once per boundary: the CatalogDisplayNamePattern table (tenant, entity type, category, language, parts)
// CatalogDisplayNames: each dialect's statements, the triggers, RecomputeAsync, EnsureTriggersAsync
// permissions: catalog.display-names.read, catalog.display-names.manage
// PUT /api/catalog/display-names/{entityType}   write a pattern (an empty one removes it)
// GET /api/catalog/display-names/{entityType}   the tenant's patterns
// RecomputeCatalogDisplayNamesJob               queued by every pattern written (with Pragmatic.Jobs)
```

A pattern is text with tokens: `@Code`, a member of the entity; `@Category.Title`, a member of its
direct parent; `@RoomTypes.Count`, the number of its direct children; `@{CustomFields.floor}`, a
custom field, when the entity has `[HasCustomFields]`; `@@` is the character `@`. A token deeper
than that is refused when the entity compiles (`PRAG0752`), an unknown one too (`PRAG0753`), and
so is a `[ClassifiedBy]` member the entity does not have (`PRAG0754`). The endpoint refuses the same
tokens with 422.

### What happens automatically

- **The database composes the name**, in one statement, at every save on EF Core and the Sql
  engine: the tenant's pattern for the record's category in each language it has one, else the
  tenant's pattern for the type. A tenant with no pattern at all gets the attribute's, in the host's
  default language, and without one the record's key. The tenant's patterns replace the attribute's: a name
  holds the languages the tenant wrote. A localized token is read in the pattern's language, then the
  default one.
- **A pattern written recomputes the names** in the database, in batches of 500 keys of the key's
  order, by an `UPDATE` each: no record is read into the application. With Pragmatic.Jobs the action
  queues the boundary's job; without it, the request recomputes. The job is parameterless, so it
  writes every name of the boundary, every tenant's.
- **A change to a table a token reads** (the parent's member, a child added, moved or removed)
  rewrites the names that read it, by a trigger on that table, whatever wrote the change: the
  application, a script, another service. The host installs the triggers after its migrations
  (`EnsureTriggersAsync`, dropping the previous ones first).
- **A grid sorts by the name in the caller's language**, then its language, then `en`:
  `[Sort(MapTo = "DisplayName", ByLabel = true)]` on a query.

Its limits, as built today: the documents engine refuses the attribute (`PRAG3116`); the triggers are
installed only where Pragmatic.Migrations runs, since it declares no trigger or function as a
migration object: a host that creates its schema another way calls
`{Boundary}DisplayNames.EnsureTriggersAsync` itself, and the same holds for EF Core, whose migrations
have no form of them. A hand-written write to the entity's own table is not renamed: only the
application's save names its own row. Names copied into other records are out of scope.

---

## `[Associates<TParent, TChild>]`

> Not in 1.0.0-alpha.7.

### Problem

One kind of link joins records of several types: a property and a room type both put an amenity
forward, a contact belongs to a company or to a project. A join table per pair multiplies tables and
reads; a generic `(Type, Id)` table that nobody checks links records that do not exist, that the caller
cannot see, or that were deleted after the link was written.

### Solution

```csharp
// ═══ What YOU write ═══
[Entity]
[Associates<Property, Amenity>(OnParentDeleted = AssociationDelete.Cascade)]
[Associates<RoomType, Amenity>(OnParentDeleted = AssociationDelete.Hide, OnChildDeleted = AssociationDelete.Hide)]
public partial class Highlight : IEntity, ITenantEntity, ITemporalRelation
{
    [AssociationRole]                        // optional: tells two links of the same records apart
    public string Placement { get; set; } = "headline";

    public DateTimeOffset ValidFrom { get; set; }    // optional: ITemporalRelation gives a link a period
    public DateTimeOffset? ValidTo { get; set; }

    public string TenantId { get; set; } = "";
}
```

```csharp
// ═══ What the SG generates ═══
public partial class Highlight : IAssociation
{
    public string ParentType { get; set; } = "";   // the type's name: "Property", "RoomType"
    public Guid ParentId { get; set; }
    public string ChildType { get; set; } = "";
    public Guid ChildId { get; set; }

    public static Specification<Highlight> AssociationLinksOf(AssociationSide side, string type, Guid key);
    public static Task<PagedResult<AssociatedRecord>> ListAssociationsAsync(
        IServiceProvider services, AssociationSide side, string type, Guid key, int page, int pageSize, CancellationToken ct = default);
}
// indexes: IX_Highlights_ParentType_ParentId, IX_Highlights_ChildType_ChildId
```

The attribute is repeatable: each one declares a pair. `PRAG0755` reports a side that is not an
entity, `PRAG0756` two linked types stored under the same name, `PRAG0757` more than one
`[AssociationRole]`.

### What happens automatically

- **The save judges every link** it adds or changes, on EF Core and on both engines, whatever wrote it:
  a pair the entity does not declare (**422**), a side that is not found (**404**: never written,
  deleted, or outside the caller's filters), a frozen side (**409**), and, for a link with a period,
  another link of the same records and role whose period meets this one's (**409**). The refusal is an
  `AssociationError` (`ASSOCIATION_REFUSED`) and nothing is written.
- **Deleting a record applies each pair's policy** for its side, a soft delete included:
  `Refuse` (the default) refuses the delete while a link remains (**409**); `Cascade` removes the links
  in the same save; `Hide` leaves them, and the list no longer names the record.
- **The list reads a page of a record's links**, each with the record on the other side read through
  its repository, under the caller's filters: a record the caller cannot see is left out, and the
  display name (`[HasDisplayName]`) is the current one.

Its limits, as built today: two links added in the same save are not checked against each other for an
overlap; both sides must be in the boundary of the association; the page is cut on the links, so a
page with hidden records holds fewer, and `TotalCount` counts the links; the other sides are read one
by key each; the documents engine creates no index on the link columns; a set-based bulk write is not
judged.

---

## `[ConcurrencyAware]`

### Problem

Two users open the same entity, edit it, and save. Without concurrency control, the second save silently overwrites the first user's changes. This is called the **lost update problem**.

### Solution

Optimistic concurrency: each entity has a `RowVersion` that the database increments on every update. If you try to save with an outdated version, the save is refused with a `ConcurrencyError`.

```csharp
// ═══ What YOU write ═══
[Entity]
[ConcurrencyAware]
public partial class Invoice : IEntity { /* ... */ }
```

**One member is added to your entity**, the same whichever engine persists it:

```csharp
// ═══ In {Entity}.Traits.g.cs ═══
public ulong RowVersion { get; internal set; }
```

You read it (to send it to a client, to compare it); the engine writes it back after every save. On EF
Core the generated DbContext maps it as the provider's row version:

```csharp
// ═══ In DbContext.{Boundary}.g.cs, and it depends on the provider ═══

// SQL Server: native rowversion, maintained by the database
modelBuilder.Entity<Invoice>().Property(e => e.RowVersion).IsRowVersion().HasConversion<byte[]>();

// PostgreSQL: the xmin system column, so no migration, no column of your own
modelBuilder.Entity<Invoice>().Property(e => e.RowVersion).HasColumnName("xmin").HasColumnType("xid")
    .HasConversion<uint>().IsConcurrencyToken().ValueGeneratedOnAddOrUpdate();

// anything else: a column of its own, which the generated SaveChanges advances on every update
modelBuilder.Entity<Invoice>().Property(e => e.RowVersion).IsConcurrencyToken();
```

### How it works at runtime

1. User A loads the invoice, User B loads the same invoice; both hold the same token
2. User A saves → the token moves on
3. User B saves → the `UPDATE ... WHERE RowVersion = @old` matches no row

What reaches your code is **not** an exception. The generated repository's `SaveChangesAsync` changes
shape when the entity is `[ConcurrencyAware]`:

```csharp
// on a [ConcurrencyAware] entity
public async Task<Result<int, ConcurrencyError>> SaveChangesAsync(CancellationToken ct = default);

// on any other entity
public Task<int> SaveChangesAsync(CancellationToken ct = default);
```

So the conflict arrives as a `ConcurrencyError` (`Code = "CONCURRENCY_CONFLICT"`, `StatusCode = 409`)
and you handle it like any other `Result` failure: reload, merge, retry.

Saving through `IUnitOfWork.SaveChangesAsync` instead of the repository, the same conflict is a
`PersistenceRuleViolationException` whose `Error` is that `ConcurrencyError`, on every engine; the host
renders it as a 409. It is not run through the constraint classifier: a stale row is two writers meeting
rather than a rule the schema enforces, and it keeps an error of its own instead of becoming a
`DbConflictError` beside a duplicate key.

---

## `[BelongsTo<TBoundary>]`

### Problem

Large applications have many entities. Putting them all in one DbContext becomes unwieldy: slow model building, confusing navigation properties across unrelated domains.

### Solution

Boundaries partition entities into logical groups. Each boundary maps to a DbContext.

```csharp
// Define boundaries as empty marker classes
public class BillingBoundary;
public class BookingBoundary;

// Assign entities
[Entity]
[BelongsTo<BillingBoundary>]
public partial class Invoice : IEntity { /* ... */ }

[Entity]
[BelongsTo<BookingBoundary>]
public partial class Reservation : IEntity { /* ... */ }
```

You never write a DbContext. The host declares a database and pairs each module to it, and the
generator emits one DbContext per boundary from that pairing:

```csharp
[PragmaticDatabase(Provider = DatabaseProvider.PostgreSql, ConfigKey = "ConnectionStrings:App")]
public sealed class AppDatabase : PragmaticDatabase;

[Include<BillingModule, AppDatabase>]
public sealed class AppHostModule;
```

See [DbContext Generation](/modules/persistence/efcore-01-dbcontext-generation/) for how boundaries connect to DbContexts.

---

## `[PersistenceEngine]`

### Problem

An application's entities are written the same whichever engine stores them, so something has to say which
one does. Deciding it from the packages a project happens to reference stops working the moment two engines are
referenced.

### Solution

The boundary names its engine; every entity of that boundary is persisted by it.

```csharp
[Boundary]
[PersistenceEngine(PersistenceEngineKind.EfCore)]
public partial class BillingBoundary;
```

An entity's boundary is the one the generator already finds: its `[BelongsTo<T>]`, else the boundary that claims
it with `[Owns<T>]`, else the only `[Boundary]` of its assembly.

The marker is optional while the compilation references one engine: that one is the default, and an application
on EF Core alone writes nothing. With two or more referenced, an entity whose boundary names none is `PRAG0743`;
a boundary naming an engine the compilation does not reference is `PRAG0744`.

The host checks again. The marker reaches it in the module's metadata, and the host decides against the engines
the host references: a module that references only EF Core and names nothing compiles, and its entities are
`PRAG0743` in a host that also references Sql. There the diagnostic has no source location, since the entity is
declared in another project; the message names the entity and its boundary.

The generator splits its output by the entity's engine. The entity's shape (the key, the stamps, the owner and scopes,
the relations, the change tracking, the filter classes a caller names, the specifications, the CRUD permissions) is
emitted for every engine, since every engine reads the same members. The repository, the `DbContext`, the
configuration, the projections over `IQueryable` and the queries are EF Core's, and only an entity EF Core persists
gets them.

On the Sql and documents engines (`PersistenceEngineKind.Sql`, `PersistenceEngineKind.Documents`) the same entity
gets the engine's repository and unit of work instead. What that engine serves and what it does not is in
[Engines](/modules/persistence/21-engines/).

---

## `[Lookup]`

### Problem

Some entities are reference data that rarely changes: countries, categories, statuses. Querying the database for these on every request wastes resources.

### Solution

`[Lookup]` marks an entity as a lookup table. At application startup, all records are loaded into an in-memory cache. Subsequent access is synchronous and instant, with zero database queries.

```csharp
// ═══ What YOU write ═══
[Entity]
[Lookup]
[BelongsTo<CatalogBoundary>]
public partial class Category : IEntity
{
    public string Name { get; private set; } = "";
}
```

```csharp
// ═══ What the SG generates ═══

// {Ns}.Category.LookupCacheLoader.g.cs
public sealed class CategoryLookupCacheLoader : ILookupCacheLoader
{
    public Task LoadAsync(IServiceProvider serviceProvider, CancellationToken ct);
    public Task LoadForTenantAsync(IServiceProvider serviceProvider, string tenantId, CancellationToken ct);
    public Type EntityType { get; }
    public Task ReloadAsync(IServiceProvider serviceProvider, string? tenantId, CancellationToken ct);
}

// _Infra.Persistence.LookupCache.g.cs: one per assembly
public static class CatalogLookupCacheRegistrationExtensions
{
    // registers every ILookupCache<T, TId> as a singleton, every loader, and the hosted service
    public static IServiceCollection AddCatalogLookupCaches(this IServiceCollection services);
}
```

A Pragmatic host calls `Add{Prefix}LookupCaches()` itself: the assembly's persistence metadata names it.
Outside a Pragmatic host, call it from your own registration. `{Prefix}` is the identifier derived from
the common namespace of the lookup entities, so an assembly whose lookups all sit under `Showcase.*`
generates `AddShowcaseLookupCaches()`.

The cache, the preload and the reload are `Pragmatic.Persistence.Caching`'s, the same on every engine.
Only the loader's read depends on the engine. On EF Core it is the boundary's `DbContext`. On the Sql and
documents engines it is the entity's `IReadRepository<T>`, which the boundary's `Add{Boundary}Persistence`
registers.

The preload runs in `LookupPreloadHostedService` at startup, sequentially, and **fails fast**: a loader
that throws stops the application rather than leaving a half-filled cache to surface later as scattered
`KeyNotFoundException`s.

A write to a lookup entity reloads its cache once it commits. `LookupCacheReloadObserver`, registered by
the same method, is an `ICommitObserver`, so every engine calls it after the commit that carried the write:
- on EF Core, at the save when it ran in no transaction and at the commit when it ran in one;
- on the Sql and documents engines, at the session's commit.

A rolled-back write reloads nothing. A tenant-scoped lookup reloads the writing tenant's cache only.

The other instances of the host hear the write through the cache's invalidation broadcast. The reload
also invalidates the tag `pragmatic:lookup:{Entity}` through `ICacheStack`, and with
`AddRedisCacheInvalidationBroadcast` (`Pragmatic.Caching.Redis`) every other instance receives it. Its
`LookupCacheInvalidationObserver` then reloads the same lookup there; a tenant-scoped lookup is reloaded
for every tenant that instance loaded. ⚠️ Without the broadcast, the reload stays in the writer's process:
another instance keeps the rows it loaded until it restarts. The broadcast is pub/sub, so an instance that
misses a message also keeps its rows until its next reload.

### Retiring a row: `Active`

A lookup row is rarely deleted: the rows that reference it still need to read it. `Active` names the
`bool` property that says whether a row may still be chosen:

```csharp
[Entity]
[Lookup(Active = nameof(IsActive))]
public partial class Category : IEntity
{
    public string Name { get; private set; } = "";

    [DefaultValue(true)]
    public bool IsActive { get; private set; } = true;
}
```

A generated mutation that writes a key to `Category` then refuses a retired row. The check runs in the
generated `ApplyToEntity`, reads the row from the lookup cache, and answers 422 with
`validation.option.inactive` and the key, as an inactive `[Option]` of an `[OptionSet]` does. A retired row
stays in the cache, on the rows that hold it, and on every read.

⚠️ **Choosing is not keeping.** The check compares with the key the entity held before the write. An update
that sends the same retired key back, or leaves it out, passes, so an edit form that round-trips the value
keeps working on the old rows.

A key the cache does not hold is not judged here: a row committed by another instance may not have reached
this one's cache yet. The foreign key constraint answers for a key that names no row, and
`[RequireExists<T>]` turns that into a 404 before the write.

An `Active` that names no readable `bool` property of the row is an error, `PRAG0647`: the check would be
emitted nowhere, and every row would stay choosable.

### Showing a row: `Label`

`Label` names the property a row is shown by, a `string` or a `LocalizedString`:
`[Lookup(Label = nameof(Category.Title))]`. A DTO member marked `[OptionLabel("CategoryId")]`, over the
foreign key that names the row, then reads it in the query that reads the entity: see
[The label on a DTO](#the-label-on-a-dto-optionlabel).

### Usage

```csharp
public class ProductService(ILookupCache<Category, Guid> categories)
{
    public Category GetCategory(Guid id)
        => categories.Get(id);              // synchronous, zero DB query; throws if the id is unknown

    public bool TryGetCategory(Guid id, out Category? category)
        => categories.TryGet(id, out category);

    public IReadOnlyList<Category> GetAll()
        => categories.GetAll();             // all categories, from memory
}
```

### When to use

- Reference data that changes infrequently (countries, currencies, categories)
- Data accessed on almost every request (roles, statuses)

### When NOT to use

- Data that changes frequently (you'd need cache invalidation)
- Large datasets (thousands of records in memory)

---

## `[TenantOptions]`

### Problem

An `[OptionSet]` is fixed when the code is compiled, and a `[Lookup]` table is the same for every tenant.
Some lists belong to each tenant: the segments a customer can be filed under, the reasons an order can be
cancelled. Written by hand, each list is a table, a configuration, an endpoint to manage it and a check on
every write that chooses from it.

### Solution

Mark a `string` member with the set it draws from:

```csharp
[Entity]
public partial class Property : IEntity, ITenantEntity
{
    [TenantOptions("segment")]
    public string? Segment { get; private set; }
}
```

The generator writes one option table per boundary, `{Boundary}Option` (`CatalogOption`), on
`TenantOptionBase`: set, key, label (a `LocalizedString`), active, order. Its rows belong to the tenant
that wrote them when an entity that declares a member is an `ITenantEntity`, and the tenant filter applies
to them like to any tenant entity. Every set of the boundary shares the table, unique on tenant, set and
key. The table is written for EF Core, the Sql engine and the documents engine alike.

With Actions referenced the generator also publishes the operations that manage the options:

| Route | Operation | Permission |
|---|---|---|
| `POST /api/{boundary}/options` | adds an option: `set`, `key`, `label`, `order` | `{boundary}.options.manage` |
| `PUT /api/{boundary}/options/{optionId}` | changes its `label`, `active`, `order` | `{boundary}.options.manage` |
| `GET /api/{boundary}/options/{set}` | lists a set, in its order, paged | `{boundary}.options.read` |

A duplicate key in a set answers 409. An option is retired, not deleted: `active: false`.

A generated mutation that writes the member looks the key up before anything is saved: a key the tenant
has not listed answers 422 with `validation.option.unknown`, a retired one with `validation.option.inactive`.
The lookup is a query, run by the invoker after the generated `ApplyToEntity` has recorded which keys the
write would change.

⚠️ **Choosing is not keeping.** As for an `[OptionSet]` and a retired lookup row, the lookup runs only for
a key the write would change: an update that sends back the key the row holds, or leaves it out, passes.

Refused at compile time: a member that is not a `string` (`PRAG0648`), and a set name that is empty or
over 64 characters (`PRAG0649`).

### The label on a DTO: `[OptionLabel]`

A DTO shows the label of an option, not its key, by naming the member that holds the key:

```csharp
[MapFrom<Property>]
[GenerateProjection]
public partial class PropertyLabelsDto
{
    public string? Segment { get; init; }

    [OptionLabel("Segment")]
    public string? SegmentLabel { get; init; }

    public Guid? CategoryId { get; init; }

    [OptionLabel("CategoryId")]
    public string? CategoryLabel { get; init; }
}
```

The label is in the language of the request (`CultureInfo.CurrentUICulture`). Where it comes from depends
on the member:

- an enum marked `[OptionSet]`: the compilation's translation files, through the generated
  `{Enum}Options.Label(value)`; a value with no translation reads its key. It is read in every path,
  `FromEntity` included.
- a member marked `[TenantOptions]`: the label the caller's tenant wrote for the key in the boundary's
  option table, read by the query that reads the entity (a correlated subquery, under the table's tenant
  filter). A null key, or a key the tenant has not listed, reads null.
- a foreign key to a lookup that names its label, `[Lookup(Label = nameof(Category.Title))]`: that member
  of the row the key names, read by the same kind of subquery. A `LocalizedString` is read in the request's
  language, a `string` as it is. A null key reads null. A `Label` that names no readable `string` or
  `LocalizedString` property of the row is an error, `PRAG0653`.

⚠️ **A label from a table is read by the query, not in memory.** `FromEntity` on an entity already loaded
leaves it null, since the table is not in memory. An EF Core `DbContext` the generator registers
calls `UseOptionLabels()` on its options, which rewrites the read; a context built by hand calls it too,
or the query is refused with a message that names the table.

The label is read on EF Core and on the Sql engine. The documents engine refuses a query whose DTO reads
one (`PRAG3108`).

### Sorting and filtering by the label: `ByLabel`

A query sorts or filters by what the caller reads, not by the key the row stores, by naming the member
that holds the option and setting `ByLabel`:

```csharp
[Query<Property>]
public partial class PropertiesBySegmentQuery
{
    [Filter(MapTo = "Segment", ByLabel = true)]          // the label contains the text
    public string? SegmentLabel { get; init; }

    [Sort(MapTo = "CategoryId", ByLabel = true)]         // ordered by the category's title
    public SortDirection? CategorySort { get; init; }
}
```

The label is the one `[OptionLabel]` reads, from the same three sources, computed by the database in the
statement the query runs: an enum's labels are written into it as a `CASE` of its keys, a table's label
is a correlated subquery. A filter matches the labels that contain the text (`Contains`, the default for
a `string`). A row whose option has no label sorts as a null.

A table's label, or the row's own `LocalizedString`, is stored content: the database reads it in the
request's **content language** (`X-Content-Language`, see the Internationalization module's concepts),
then its language, the application's fallback chain, `en`, and then the other supported cultures in
ordinal order, which stand for the "any translation" a label read in memory takes last. So a grid
sorts as its rows read whenever a stored label holds supported cultures only. An enum's labels ship with
the application: they are computed in memory, in the **interface** language, before the statement runs.

⚠️ The Sql engine names at most sixteen languages in a statement: a longer order is cut, and a label
translated only past the cut sorts as a null. An application that declares no `SupportedCultures` has no
"any translation" step in its statements.

Refused at compile time: `ByLabel` over a member that holds no option (`PRAG0654`), and `ByLabel` on a
`[Filter]` or `[Sort]` of a type that is not a `[Query]` — a `[FilterDto]`, a grid filter, a resource's
override — whose generator does not compute the label (`PRAG0655`). On the Sql engine, a computed
ordering key the engine cannot translate is refused where it is written (`PRAG3042`).

Where it runs: the Sql engine on SQLite, PostgreSQL, SQL Server, MySQL and Oracle; EF Core on SQLite,
PostgreSQL, SQL Server and Oracle (`UseOptionLabels()` translates the language of a label). On EF Core
with MySQL, a sort or a filter by a table's label is refused by EF Core when the query runs. The
documents engine refuses the query (`PRAG3108`).

---

## `[StateMachine<TEnum>]`

### The Problem

Entities with status fields (`Pending → Approved → Shipped → Delivered`) need transition validation. Without it, any code can set `order.Status = Delivered` directly, skipping required steps and violating business rules.

### The Solution

Define allowed transitions on the enum itself:

```csharp
public enum OrderStatus
{
    [InitialState]
    Draft,

    [TransitionFrom(OrderStatus.Draft)]
    Pending,

    [TransitionFrom(OrderStatus.Pending)]
    [RaisesEvent<OrderApprovedEvent>]
    Approved,

    [TransitionFrom(OrderStatus.Approved)]
    Shipped,

    [TransitionFrom(OrderStatus.Shipped)]
    [RaisesEvent<OrderDeliveredEvent>]
    Delivered,

    [TransitionFrom(OrderStatus.Pending)]
    [TransitionFrom(OrderStatus.Approved)]
    Cancelled
}
```

Apply it to the entity:
```csharp
[Entity]
[StateMachine<OrderStatus>]
public partial class Order : IEntity
{
    public OrderStatus Status { get; private set; }     // yours, see below
}
```

### What the Source Generator Produces

```csharp
public partial class Order
{
    // Returns VoidResult<IError>: it never throws
    public VoidResult<IError> TransitionTo(OrderStatus targetState);

    public bool CanTransitionTo(OrderStatus targetState);

    public ReadOnlySpan<OrderStatus> AllowedTransitions();
}
```

The `Status` property is **yours**: declare it on the entity, and name it in the attribute when it is
not called `Status`.

```csharp
[Entity]
[StateMachine<OrderStatus>]
public partial class Order : IEntity
{
    public OrderStatus Status { get; private set; }     // you write this
}
```

If the entity has no property of that name the generator says so (**PRAG0623**) instead of emitting
code that names a member you never wrote.

### Guarding a transition

A transition can be refused by your own code as well as by the graph. Declare a parameterless
`CanEnter{State}()` returning `bool` and the generated `TransitionTo` calls it before moving:

```csharp
public partial class Order
{
    private bool CanEnterShipped() => LineItems.Count > 0;
}
```

### Key Attributes

| Attribute | Target | Purpose |
|-----------|--------|---------|
| `[StateMachine<TEnum>]` | Entity class | Enables state machine with generated Status property |
| `[InitialState]` | Enum value | Marks the starting state (exactly one required) |
| `[TransitionFrom(name)]` | Enum value | Declares a legal source state (AllowMultiple) |
| `[RaisesEvent<TEvent>]` | Enum value | Raises domain event on successful transition (AllowMultiple) |

### One state machine per entity

`[StateMachine<TEnum>]` is not `AllowMultiple`: an entity carries one. `Property` names which property
holds the state, for when it is not called `Status`:

```csharp
[Entity]
[StateMachine<FulfillmentStatus>(Property = nameof(FulfillmentState))]
public partial class Order : IEntity
{
    public FulfillmentStatus FulfillmentState { get; private set; }
}
```

A second, independent lifecycle on the same entity is usually a sign that two aggregates are hiding in
one: model it as a second entity, or drive it from your own code.

### Usage

```csharp
var order = Order.Create("ORD-001", 199.99m, customerId);
// order.Status == OrderStatus.Draft, the [InitialState]

var result = order.TransitionTo(OrderStatus.Pending);
// result.IsSuccess == true

var invalid = order.TransitionTo(OrderStatus.Delivered);
// invalid.IsSuccess == false
// invalid.Error is a Pragmatic.Result.Http.ConflictError, StatusCode 409,
// whose Reason names both states: "Cannot transition from 'Pending' to 'Delivered'."
```

`TransitionTo()` returns `VoidResult<IError>`: **it never throws**. Handle it like any other failure:

```csharp
return order.TransitionTo(OrderStatus.Approved)
    .Match(
        success: () => Results.Ok(),
        failure: e => Results.Problem(statusCode: e.StatusCode, detail: e.Message));
```
