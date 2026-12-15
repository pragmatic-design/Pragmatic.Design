using Pragmatic.Actions.Attributes;
using Pragmatic.Persistence.Entity;

namespace PragmaticNaming.Tests;

/// <summary>The warehouse, on the Sql engine: its tables in the database EF Core's boundary shares.</summary>
[Boundary]
[PersistenceEngine(PersistenceEngineKind.Sql)]
public sealed partial class WarehouseBoundary;
