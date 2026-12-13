using Pragmatic.Actions.Attributes;
using Pragmatic.Persistence.Entity;

namespace PragmaticNaming.Tests;

/// <summary>The reviews, on the documents engine (MongoDB).</summary>
[Boundary]
[PersistenceEngine(PersistenceEngineKind.Documents)]
public sealed partial class ReviewsBoundary;
