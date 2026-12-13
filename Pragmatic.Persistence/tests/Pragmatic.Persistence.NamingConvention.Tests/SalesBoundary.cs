using Pragmatic.Actions.Attributes;
using Pragmatic.Persistence.Entity;

namespace PragmaticNaming.Tests;

/// <summary>The sales, on EF Core: its tables in the database the Sql engine's boundary shares.</summary>
[Boundary]
[PersistenceEngine(PersistenceEngineKind.EfCore)]
public sealed partial class SalesBoundary;
