# Declarations on the entity that generate more than a column

Part of `pragmatic-use-persistence`, which keeps what most tasks need. This file holds
what a task reads only when it reaches it.


Six attributes that carry their weight and are easy to miss.

**`[Invariant]`: a rule about the whole aggregate.** A parameterless instance method returning
`bool` and **at least `internal`**. It runs after the operation's body and *before* persist; a `false`
rejects the operation with `InvariantViolationError` (HTTP 422). Which operations, exactly, is below:
it is not every write.

```csharp
[Invariant("An amenity cannot have more than 20 keywords", MessageKey = "error.too_many_keywords")]
internal bool KeywordsWithinLimit() => Keywords.Count <= 20;
```

⚠️ **`private` does not work, and writing a rule nobody calls from outside as `private` is the natural
mistake.** The invoker is a generated class beside the entity, so it can only call what the entity lets
its assembly call. Five conditions have to hold (parameterless, instance, returns `bool`, at least
`internal`, a name no other invariant of the entity uses), and failing any of them is **PRAG0463**, an
error that names which condition failed.

Use it for what must hold about the *whole* entity. Property attributes validate a field in
isolation; this validates the aggregate, and it is the last gate before the write **on that path**.

**`MessageKey` is how the refusal reaches the caller in their language.** It is an error key's base, as
every other error's is, so the translation files carry `error.too_many_keywords.title` (the sentence)
and `.detail` (what it explains); the `Message` above is what a host with no translation for the key
answers. Write it as a string, not as a `TKeys` constant: a base is a nested type in that class,
whose members are those two suffixes.

Without it the refusal reports `error.invariant.violation`, which **every** invariant in the
application shares: translating it means giving up which rule refused, so an application ends up
sending the English sentence to a caller who asked for another language.

**`ErrorCode`, `Member` and `Parameters` say what the refusal carries.** The code replaces
`INVARIANT_VIOLATION`, so a client switches on the rule; the member is reported as `member` and keys
an `errors` map, as a field's validation failure is; each name in `Parameters` is read off the row that
broke the rule and fills its `{Name}` in the message and its translation.

```csharp
[Invariant("The amenity {Name} cannot have more than 20 keywords",
    ErrorCode = "AMENITY_TOO_MANY_KEYWORDS", Member = nameof(Keywords), Parameters = [nameof(Name)])]
internal bool KeywordsWithinLimit() => Keywords.Count <= 20;
```

A name that is not an instance property or field of the entity, or a parameter whose getter is
`private`, is **PRAG0471**.

**A `[PartOf]` child carries its own**, and the aggregate's invoker checks them after it has merged
it, which is the only write path a child has, so it is the only place they could be checked. Put the
rule about a line on the line.

**Which operations check it.** A `[Mutation]` checks every rule of the aggregate it writes. A
`[DomainAction]` that loaded the aggregate with `[LoadEntity]` checks the rules it **can answer**:
those whose body reads no navigation outside that action's `Include` list.

⚠️ That qualification is a measurement, not caution. An action includes what its own body needs, so a
rule over a navigation it left out would read an **empty collection**: on an invoice, voiding includes
the lines and not the payments, and a rule over the payments would compare a real amount against
nothing and refuse a void that is correct. Checking it would add a 422 to a request that should
succeed.

⚠️ **Still not every write.** A repository `Add`/`Remove` from a job or a seeding step runs no
invariant, and neither does an action that changes the aggregate without loading it through
`[LoadEntity]`. A rule that must hold everywhere is enforced by the entity's own method, which every
caller goes through.

**`[Audited]` on the entity** records who changed what and when, without a line of your code: with
`Pragmatic.Audit.EFCore` referenced, the host registers `AuditDbContext` and `AddAuditTrail()` on the
entity's database, whose migration creates the trail's tables.

**`[OptionSet]` on an enum: stored and sent by a key, not by its number.** A plain enum is stored as
its number, so reordering or renumbering its members silently reinterprets every row already written.
An option set is stored as a text key (column of 64) on EF Core, the Sql engine and the documents
engine, inside a `[ValueObject]` too, and it travels as that key in JSON, routes, queries, the
OpenAPI document and both generated clients.

```csharp
[OptionSet]
public enum DispatchState
{
    Planned,                      // key "planned": the member's name, camelCased
    [Option("on-the-road")] Moving,
    Delivered,
    [Option(Active = false)] Held, // kept for the rows that hold it, no longer offered
}
```

The generated `DispatchStateOptions` converts both ways (`ToKey`, `TryFromKey`, `FromKey`) and answers
`IsActive`. A stored key no member declares throws when read: it is a row something else wrote, not a
default. A key is the contract, so rename the member freely and never the key.

⚠️ **Inactive means "may not be chosen", not "may not exist".** A mutation that sets an inactive option
is refused with `validation.option.inactive` (422), on the root and on nested child mutations alike; one
that sends back the value the row already holds, or leaves it out, passes, so old rows stay editable.

Refused at compile time: two members with one key (**PRAG0643**), a `[Flags]` enum (**PRAG0644**), an
enum nested in a type (**PRAG0645**), a key that is empty or over 64 characters (**PRAG0646**).

**A lookup row retired, not deleted**: `[Lookup(Active = nameof(IsActive))]` names the `bool` property
that says whether a row may still be chosen. A generated mutation that sets a key to a retired row is
refused with 422 `validation.option.inactive`, read from the lookup cache; one that keeps the key the
entity already held passes. A name that is not a readable `bool` property is **PRAG0647**.

**A list each tenant edits**: `[TenantOptions("segment")]` on a `string` member. The generator writes
one `{Boundary}Option` table per boundary (set, key, `LocalizedString` label, active, order; per tenant
when the entity is an `ITenantEntity`), and with Actions `POST`/`PUT /api/{boundary}/options` and
`GET /api/{boundary}/options/{set}` under `{boundary}.options.manage` / `.read`. A generated mutation that
sets a key the tenant has not listed answers 422 `validation.option.unknown`, a retired one
`validation.option.inactive`; keeping the held key passes. Not a string: **PRAG0648**; a set name empty
or over 64 characters: **PRAG0649**.

**An option's label, in the caller's language**: on a DTO, `[OptionLabel("Segment")] string? SegmentLabel`
reads the label of the option the member holds: an `[OptionSet]` enum's from the translation files, a
`[TenantOptions]` member's from the tenant's table, a foreign key's from the `[Lookup(Label = …)]` member
of the row (**PRAG0653** if it is not text). On a `[Query]`, `[Sort(MapTo = "Segment", ByLabel = true)]`
and `[Filter(MapTo = "Segment", ByLabel = true)]` order and match by that label, computed in the database.
A `LocalizedString` is read there in the culture, its language, then `en` only — not the app's fallback
chain. A member with no option: **PRAG0654**; `ByLabel` outside a `[Query]`: **PRAG0655**. A table's label
is read by the query, never by `FromEntity`; a hand-built EF Core context calls `UseOptionLabels()`.

**`[GenerateHierarchy]` on a self-referencing entity** generates `GetDescendants` /
`GetAncestors` as recursive CTEs, so a tree query is one call and one round trip instead of a loop.

**`[Published]` on a boundary's query** declares it a read contract another boundary may consume,
and generates that contract. `ContractName` renames it. Without it, a cross-boundary read has no
declared shape.

**`[SearchAcross("Name", "Code", "Email")]` on a query or grid-filter property**: one search box,
several columns, joined by `||`:

```csharp
[SearchAcross(nameof(Property.Name), nameof(Property.City), IgnoreCase = true)]
public string? Search { get; init; }
```

`IgnoreCase = true` lowers both sides; without it PostgreSQL compares as written, so "rossi" does not
find "Rossi". On a property that is not a `string` it is **PRAG0703**.

And on a filter property, **`[ComplexFilter]`** receives a whole filter object as JSON in one query
parameter: the property's type must be a `[FilterDto<TEntity>]`, and the generated `Apply()` delegates
to that DTO's own `ApplyFilter`. It is how a rich client sends a nested AND/OR structure, not an escape
hatch to arbitrary code.

**`[HasCustomFields]` on an entity** (not in 1.0.0-alpha.7) gives it the fields each tenant defines,
instead of a JSON bag or a column per customer request: a `CustomFields` column on the entity, and on the
boundary a definitions table with its endpoints (`/api/{boundary}/custom-fields`, and a `/form` for the
UI). Every save, on EF Core, the Sql engine and the documents engine, is judged against the definitions
(422, or 403 for a field the caller may not write). A query answers only the fields the caller may read,
and its result's `CustomFields` needs a setter (**PRAG0751**). A `[GridAdapter<T>]` filters and sorts on
`customFields.<id>` when the endpoint passes `CustomFieldSources.ColumnsAsync(...)`. On the documents
engine the values are a subdocument of native values with a wildcard index on MongoDB, and a field id
that cannot be one field's name (a `.`, a leading `$`) is refused.

**`[HasDisplayName("@Code @Customer.Name")]` on an entity** (not in 1.0.0-alpha.7) gives it a `DisplayName`
(`LocalizedString`) the database composes at every save, from each tenant's pattern per entity type, per
category (`[ClassifiedBy("CategoryId")]`) and per language, written at `PUT /api/{boundary}/display-names/{entityType}`.
Do not build the name in C#, nor write it from a mutation: a pattern written recomputes every name in the
database by a job, and a change to the parent or the children a token reads rewrites them by a trigger.
A token is a member, a direct parent's member or a direct children's `.Count` (deeper: **PRAG0752**; unknown:
**PRAG0753**). Sort a grid by it with `[Sort(MapTo = "DisplayName", ByLabel = true)]`. The triggers are installed
by the host after Pragmatic.Migrations; the documents engine refuses the attribute (**PRAG3116**).

**`[Associates<TParent, TChild>]` on an entity** (not in 1.0.0-alpha.7) makes it a link table for several
pairs of types, one attribute per pair, instead of a join table per pair or an unchecked `(Type, Id)` table.
The generator adds `ParentType`, `ParentId`, `ChildType` and `ChildId`; mark the member that tells two links
apart `[AssociationRole]`, and implement `ITemporalRelation` to give a link a period. Every engine's save
refuses an undeclared pair (422), a side it cannot read (404: deleted, filtered out, never written), a frozen
side and an overlapping period (409), as `ASSOCIATION_REFUSED`. Deleting a side applies the pair's
`OnParentDeleted`/`OnChildDeleted`: `Refuse` (default, 409), `Cascade`, or `Hide`. Read a record's links,
with the other side's current `DisplayName`, through the generated `ListAssociationsAsync`. Not an entity:
**PRAG0755**; two linked types with one name: **PRAG0756**; two roles: **PRAG0757**.

**`[AuditHistory]` on a member of an `[Audited]` entity** (not in 1.0.0-alpha.7) says how its history keeps
it: in full (the default, no attribute needed), `AuditValue.ChangedOnly` (no value), `AuditValue.Omitted`
(not recorded), and `ReadPermission` for who reads its values. The history is read at
`GET /api/{boundary}/{entities}/{id}/history`; see `pragmatic-use-audit`. Not recordable, or not audited:
**PRAG0758**.

**`[GridExport]` beside a DevExpress `[GridAdapter<T>]`, and `[Importable<TCreate, TUpdate>(Key = …)]` on an
entity** (not in 1.0.0-alpha.7) generate the file routes instead of a hand-written export or loader. The export,
`POST /api/{boundary}/{entities}/export?format=json|csv|xlsx`, writes the rows the grid request in the body
selects, filtered and sorted as the grid shows them, with translated headers. The import,
`POST /api/{boundary}/{entities}/import?dryRun=true|false`, reads a JSON, CSV or XLSX file and writes each row
through the mutation, update when the key matches a record: each row is judged, permitted and audited as a
write through the API, and a refused row does not stop the others. Above `JobAboveRows` the file is kept in
`IFileStorage` and runs as a job, followed at `GET /api/{boundary}/{entities}/imports/{id}`. Each has its own
permission (`{boundary}.{entity}.export` / `.import`). CSV and XLSX need `Pragmatic.Documents.Csv` /
`.Xlsx` referenced (**PRAG0760**); not a DevExpress grid: **PRAG0759**; two grids: **PRAG0761**; an import
that cannot be built: **PRAG0762**; a job without Jobs and Storage: **PRAG0763**.

**`[VisibleBy<TDimension>(nameof(SiteId))]` on an entity** (not in 1.0.0-alpha.7) shows each caller only the rows
of the organizations, sites or departments they work in, instead of a hand-written query filter. A dimension is a
class, `sealed class Site : IVisibilityDimension<Guid> { public static string ClaimType => "site"; }`; the
caller's ids come from `IVisibilityDimensionResolver`, by default one claim per id. The rule holds on every read
(root, include, projection, count) and every write (update and delete answer 404), on EF Core, the Sql engine and
the documents engine, as `column IN (caller's ids)` on an index the generator adds. A row with no value is
everyone's; a caller with no ids sees only those; the entity's `view-all` and the elevated modes lift the rule; an
anonymous caller sees nothing. Not a dimension: **PRAG0764**; no such property: **PRAG0765**; a column that is
not the key's type or its nullable: **PRAG0766**.

**`[EnableUserData]` on the boundary, and `[UserData("kind")]` on a payload type** (not in 1.0.0-alpha.7) keep
each user's saved grid layouts and other documents in a `__UserData` table of the boundary's database, instead of
a hand-written preferences table. The routes, `/api/{boundary}/user-data/{kind}?target=` (list, `/default`, save)
and `/api/{boundary}/user-data/documents/{id}` (get, change, `/share`, delete), are generated actions: a document
is the caller's, one someone else did not share is not found, and one shared with the caller's role or the tenant
is read-only (`readOnly: true`, changes 403). Sharing needs `{boundary}.user-data.share`. A payload must read as
its kind's type (400 otherwise); the framework declares `GridLayout` (`grid-layout`: columns, sort, filter, page
size). A DevExpress request with `layout: id` gets that layout through `UserData<TBoundary>.WithLayoutAsync`: both
filters, the request's sort when it has one. On the Sql and documents engines the boundary's project references
`Pragmatic.Persistence.UserData.Engines`; without it, or on a class that is not a boundary: **PRAG0767**.

**`[EnableReportQueries]` on the boundary, and `[Reportable]` on the members a report may name** (not in
1.0.0-alpha.7) let users write groupings and aggregates as data (filters, groups with a `year`/`month`/`day` bucket,
`count`/`sum`/`average`/`min`/`max`, ordering, a limit), kept in a `__ReportQueries` table, instead of a hand-written
report endpoint or raw SQL. `[Reportable]` goes on a property, or on the entity with a path `Member` or
`Reference.Member` (one reference away; a collection, two hops or a `[Lookup]`: **PRAG0768**), with an optional
`ReadPermission`. The routes under `/api/{boundary}/reports` are generated actions: save and change a draft
(`.reports.edit`), publish it (`.reports.publish`), list, read and run (`.reports.run`). A definition naming a member
that is not reportable or not readable by the caller is refused when saved (400). A run reads the caller's rows only
and stops at 30 s and 10,000 rows, overridable per tenant (`ReportQueries:TimeoutSeconds`, `ReportQueries:MaxRows`):
over a limit it is refused (422) naming it. The documents engine refuses reference paths and Cosmos when saved. On
the Sql and documents engines the boundary's project references `Pragmatic.Persistence.ReportQueries.Engines`;
without it, or on a class that is not a boundary: **PRAG0769**.
