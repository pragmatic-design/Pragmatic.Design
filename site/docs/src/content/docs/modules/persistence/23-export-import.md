---
title: "Export and import"
description: "A grid's rows leave the application as a file, and a file of records comes in, through routes the generator writes. The export reads"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Persistence/docs/23-export-import.md
sidebar:
  order: 24
---
A grid's rows leave the application as a file, and a file of records comes in, through routes the generator writes. The export reads
what the grid shows; the import writes each row through the entity's own mutations, so a row is judged, permitted and audited exactly as
a write through the API is.

## Export: `[GridExport]` on a grid

```csharp
[GridAdapter<Property>(Framework = GridFramework.DevExpress)]
[GridExport(InterchangeFormat.Json | InterchangeFormat.Csv | InterchangeFormat.Xlsx, MaxRows = 50_000)]
public partial class PropertyGrid;
```

`POST /api/{boundary}/{entities}/export?format=csv` takes the grid's load options as its body, the same JSON the grid sends to read a
page, and answers with a file of every row they select: filtered and sorted as the grid shows them, page after page through the
adapter's `LoadAsync(repository, options)`.

- **Headers** are the members' JSON names, translated where the module's translation file has `<entity>.<column>` (`property.city`), the
  key it already gives the entity's labels.
- **Values** are written by type: a date or an instant as ISO 8601, a number with the invariant culture, an enum by name. XLSX keeps
  numbers, booleans and `DateTime` as cells of their type, and writes anything else as the text the CSV holds.
- **Custom fields** (`[HasCustomFields]`) the caller may read are columns too, headed `customFields.<id>`.
- **More rows than `MaxRows`** (default 10,000) is refused with `INTERCHANGE_REFUSED` before a row is written.
- **A format not offered** is refused the same way. JSON is always offered; CSV when the module references `Pragmatic.Documents.Csv`,
  XLSX when it references `Pragmatic.Documents.Xlsx` (`PRAG0760` otherwise).

The grid must be a DevExpress adapter of an entity with a repository (`PRAG0759`), and one grid per entity is exported (`PRAG0761`).

## Import: `[Importable]` on an entity

```csharp
[Entity]
[Importable<CreateAmenityMutation, UpdateAmenityMutation>(Key = nameof(Name), JobAboveRows = 5_000)]
public partial class Amenity : IEntity { … }
```

`POST /api/{boundary}/{entities}/import?dryRun=true` takes a JSON, CSV or XLSX file (multipart field `file`) and answers with an
`ImportRun` whose report lists every row:

- a column is matched to a mutation member by its JSON name; **a header no member has** is listed in `unknownColumns` and ignored;
- a row whose **key** cell names an existing record is written through the update mutation, and is `Updated`; any other row through the
  create mutation, and is `Created`. With `[Importable<TCreate>]` every row creates;
- a row the mutation refuses, by validation, permission or any other failure, is `Refused` with its problems (`column`, `code`,
  `message`), and the rows after it go on: **each row is written on its own**, in its own scope and its own save;
- **`dryRun=true`** runs every row through its mutation without saving, so the report says what the real run would do and writes
  nothing.

Each row is a write of the caller's: the mutation's permission is checked per row, and an `[Audited]` entity records each row's change.

### Large files: a job

Above `JobAboveRows` rows (0, the default, never), and with `Pragmatic.Jobs` and `Pragmatic.Storage` referenced (`PRAG0763`
otherwise), the real run does not happen in the request. The file is kept in `IFileStorage`, a job is scheduled, and the answer is a
`Queued` run whose `id` is the job's. `GET /api/{boundary}/{entities}/imports/{id}` reads it: `Running` with `processed` of `total` as
each batch (`BatchSize`, default 100) ends, then `Completed` with the report, or `Failed` with the reason. The job reports through
`IJobStore.ReportProgressAsync`, kept in `JobInstance.Progress`; an import of another tenant, or an id that is not an import's, is not
found. A dry run always runs in the request.

The job's rows run as internal calls: the caller who started the import had the import permission, and the job has no caller of its
own. Each row is still judged by its mutation.

## Permissions

The export and the import each require a permission of their own, `{boundary}.{entity}.export` and `{boundary}.{entity}.import`, added
to the entity's generated permissions class and to the catalogue. Holding create and update is not the right to load a file of records,
and reading a grid is not the right to take all of it away. Following an import requires the import permission.

## Limits

- **XLSX is built in memory**, the whole sheet, before it is written; CSV and JSON stream to a temporary file.
- **Rows may move between pages** while an export reads them, as a grid's do: the export is not a snapshot.
- **A dry run sees each row alone.** Two rows of one file with the same key, or a uniqueness the database enforces at save, show only in
  the real run.
- **A required text cell that is empty** reaches the mutation as an empty string, so its validator refuses it; a required number, date or
  identifier that is empty is refused as `import.missing` before the mutation.
- **Only DevExpress grids** export, since the export reads through their `LoadAsync`.

## Diagnostics

| ID | Severity | When |
|----|----------|------|
| `PRAG0759` | Error | `[GridExport]` on a class that is not a DevExpress grid adapter of an entity |
| `PRAG0760` | Warning | A format asked for whose package is not referenced |
| `PRAG0761` | Error | Two grids of one entity are exported |
| `PRAG0762` | Error | An `[Importable]` declaration that cannot be built: key, mutation or member type |
| `PRAG0763` | Warning | `JobAboveRows` without `Pragmatic.Jobs` and `Pragmatic.Storage` |
