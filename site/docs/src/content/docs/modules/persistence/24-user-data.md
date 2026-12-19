---
title: "User data"
description: "What a user keeps for themselves (a grid's saved layouts, a search they run every morning, the columns they hide) is a document of"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Persistence/docs/24-user-data.md
sidebar:
  order: 25
---
What a user keeps for themselves (a grid's saved layouts, a search they run every morning, the columns they hide) is a document of
theirs in the boundary's own database, read and written through routes the generator writes. A document is the caller's unless they
share it, and a shared document is read-only for everyone else.

## `[EnableUserData]` on the boundary

```csharp
[EnableUserData]
public partial class CatalogBoundary;
```

The boundary's database gets a `__UserData` table, on EF Core and on both engines (on the Sql and documents engines the boundary's
project references `Pragmatic.Persistence.UserData.Engines`; `PRAG0767` otherwise, and on a class that is not a `[Boundary]`). Each
document has a **kind** (what its payload is), an optional **target** (which grid, which screen), a name, and its payload as JSON.

| Route | Does |
|---|---|
| `GET /api/{boundary}/user-data/{kind}?target=` | The caller's documents of a kind and target, and those shared with them |
| `GET /api/{boundary}/user-data/{kind}/default?target=` | The one to open with: the caller's default, else one shared with their role, else the tenant's |
| `POST /api/{boundary}/user-data/{kind}` | Saves a document (`target`, `name`, `payload`, `isDefault`); 201 |
| `GET /api/{boundary}/user-data/documents/{id}` | One document the caller can see |
| `PUT /api/{boundary}/user-data/documents/{id}` | Changes the caller's own: what is given (`name`, `payload`, `isDefault`) and nothing else |
| `POST /api/{boundary}/user-data/documents/{id}/share` | Shares the caller's own read-only with a `role` or the whole `tenant`; neither takes it back |
| `DELETE /api/{boundary}/user-data/documents/{id}` | Deletes the caller's own; 204 |

Every route needs a signed-in caller. Sharing shows a document to others, so it needs `{boundary}.user-data.share` as well; saving,
listing and changing one's own need nothing more. Marking a document the default unmarks the caller's previous default of the same kind
and target.

- A document **someone else owns and did not share** with the caller is not found (404), as if it did not exist.
- A document **shared with the caller** is listed with `readOnly: true`; changing, sharing or deleting it is forbidden (403).
- Documents never cross tenants.

The routes are generated actions (`ICatalogUserDataActions` for the Showcase's boundary), so the same operations are callable in process,
and `UserData<TBoundary>` is the service behind them.

## Kinds: `[UserData("kind")]` on the payload type

```csharp
[UserData("saved-search")]
public sealed class SavedSearch
{
    public string Text { get; init; } = "";
    public bool OnlyActive { get; init; }
}
```

The generator registers each such type under its kind when the assembly loads. A save whose kind no type declares, or whose payload
does not read as the kind's type, is refused (400): a document of a kind is always a value of its type. The framework declares one kind,
`GridLayout` (`grid-layout`): the columns (`field`, `width`, `visible`), the sort (`field`, `desc`), a filter in the grid's own format, and
the page size.

## A grid request that names a layout

A DevExpress grid request (`DevExpressLoadOptions`) carries `layout`, the id of a saved `grid-layout`. An endpoint applies it with
`UserData<TBoundary>.WithLayoutAsync(options)` before loading:

- the layout's filter and the request's are **both** applied (`and`), so a layout's filter is never lost;
- the request's sort wins when it has one, the layout's applies otherwise; the same for the page size;
- a layout the caller cannot see is not found, rather than silently ignored.

The Showcase's properties grid does this (`DevExpressSearchPropertiesEndpoint`).

## What is not covered

- **PrimeNG requests** do not take a layout: PrimeNG keeps one constraint list per field, and joining a saved filter with the request's on
  the same field is a product decision that has not been taken.
- A payload is read and written with the application's `JsonSerializerOptions`. With the reflection fallback disabled, a kind's type must
  be in a context the options resolve.
