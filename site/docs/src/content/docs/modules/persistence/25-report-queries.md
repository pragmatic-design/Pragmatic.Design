---
title: "Report queries"
description: "A report query is a grouping a user writes as data and runs again whenever they like: properties by country, a monthly sum of"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Persistence/docs/25-report-queries.md
sidebar:
  order: 26
---
A report query is a grouping a user writes as data and runs again whenever they like: properties by country, a monthly sum of
stars. It is stored in the boundary's database, checked when it is saved, fixed when it is published, and run over the caller's rows
only. The tenant's filter, `[VisibleWhen]`, the owner and the scopes apply to it as they apply to any query of the boundary.

## `[EnableReportQueries]` on the boundary, `[Reportable]` on the members

```csharp
[EnableReportQueries]
public partial class CatalogBoundary;

[Reportable("Country")]
[Reportable("CreatedAt")]
[Reportable("Segment", ReadPermission = "reports.property-segment.read")]
public partial class Property;
```

A query may name only the members an entity offers. `[Reportable]` goes on a property, or on the entity class with a path, either
`Member` or `Reference.Member` (one reference away, named `ReferenceMember` unless `Name` says otherwise). The generator writes a typed
catalog of them, so a query is composed from reads the compiler wrote and nothing is resolved by name at run time. A member is text, a
number, a date, a boolean, a `Guid` or an enum. `PRAG0768` reports any other member, and also:

- a path through a collection;
- a path two references away;
- a reference to a `[Lookup]` entity. A lookup is read from the cache in memory, not from the database, so report on its key
  (`CategoryId`).

A member with `ReadPermission` can be named only by a caller who holds that permission.

The boundary's database gets a `__ReportQueries` table, on EF Core and on both engines. On the Sql and documents engines the boundary's
project references `Pragmatic.Persistence.ReportQueries.Engines`. Without it `PRAG0769` fires, and it also fires on a class that is not
a `[Boundary]`.

## A definition

```json
{
  "source": "Property",
  "filters": [{ "field": "Country", "operator": "eq", "value": "IT" }],
  "groupBy": [{ "field": "CreatedAt", "bucket": "month" }],
  "aggregates": [{ "function": "sum", "field": "StarRating", "alias": "stars" }],
  "orderBy": [{ "column": "CreatedAt_month", "descending": false }],
  "limit": 100
}
```

- **Filters.** The operators are `eq`, `ne`, `gt`, `ge`, `lt`, `le` (on numbers and dates), and `contains` and `startswith` (on text).
- **Groups.** A group is a member. A date can be grouped by a bucket (`year`, `month`, `day`). The bucket's value is the number
  `yyyy`, `yyyymm` or `yyyymmdd`, and its column is named `{field}_{bucket}`.
- **Aggregates.** `count` takes no field. `sum` and `average` take a number. `min` and `max` take a number or a date.
- **Ordering.** The ordering names result columns.
- **Limit.** The limit cuts the rows.

A run answers the columns, each with a name and a type (`text`, `integer`, `decimal`, `boolean`, `guid`, `date`), and the rows as
arrays. An enum is answered by its name.

## Routes and permissions

| Route | Does | Permission |
|---|---|---|
| `GET /api/{boundary}/reports` | The tenant's queries | `{boundary}.reports.run` |
| `GET /api/{boundary}/reports/{id}` | One query, its draft and what is published | `{boundary}.reports.run` |
| `POST /api/{boundary}/reports` | Saves a draft (`name`, `definition`); 201 | `{boundary}.reports.edit` |
| `PUT /api/{boundary}/reports/{id}` | Changes the draft | `{boundary}.reports.edit` |
| `POST /api/{boundary}/reports/{id}/publish` | Publishes the draft: what a run reads, and its columns, fixed | `{boundary}.reports.publish` |
| `GET /api/{boundary}/reports/{id}/run` | Runs what is published | `{boundary}.reports.run` |
| `DELETE /api/{boundary}/reports/{id}` | Deletes it; 204 | `{boundary}.reports.edit` |

A definition is checked when it is saved or changed. A query is refused (400) when:

- it names a member that is not reportable;
- it names a member the caller may not read;
- it uses an operator the member does not take;
- it asks for something the boundary's engine does not run.

Publishing checks it against the catalog again. A run of a query that was never published is a conflict (409). So is
a run of a query whose entity's catalog changed after it was published, since it would no longer answer the columns
it was published with: publish it again. Queries belong to a tenant, and another tenant's query is not found.

The routes are generated actions, so the same operations can be called in process. `ReportQueries<TBoundary>` is the service behind
them.

## Limits

A run stops at 30 seconds and at 10,000 rows. A tenant can be given other limits through Pragmatic.Configuration's per-tenant values,
under `ReportQueries:TimeoutSeconds` and `ReportQueries:MaxRows`. A run over a limit is refused (422) with an error that names the limit.
It is not answered with a cut that reads as complete. A query's own `limit` below the tenant's cuts its rows instead.

## On each engine

| | EF Core | Sql engine | Documents engine (MongoDB) |
|---|---|---|---|
| Runs as | a LINQ query over the boundary's context | a chain on the boundary's session, translated at run time, with the entity's filter families ([engines](/modules/persistence/21-engines/#a-pragmatic-entity-on-the-runtime-path)) | an aggregation (`$match`, `$group`, `$sort`, `$limit`) with the session's filters in the `$match` |
| A member one reference away | joined, with the reference's query filters | joined, with the reference's live rows, tenancy and rules | refused when saved: a reference is a document of another collection, and a report does not join it |
| Cosmos DB | — | — | refused when saved: the engine does not translate a GROUP BY there |

## Why no SQL

A definition is data, never a statement. Raw SQL would read past what the boundary enforces on every query: the tenant's rows, the
owner and the scopes, `[VisibleWhen]`, a member's read permission. It would also tie a saved query to one database, when the same
boundary may run on five of them or on MongoDB. Every report reads through the catalog the generator wrote, on the boundary's own query
path, so whatever filters the boundary's other reads filters its reports too.
