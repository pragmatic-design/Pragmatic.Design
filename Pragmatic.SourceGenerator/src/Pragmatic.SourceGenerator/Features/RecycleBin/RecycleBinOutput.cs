using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Jobs.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.RecycleBin;

/// <summary>What <see cref="RecycleBinFeature" /> hands the features that wire actions, routes, jobs and the engines' reads.</summary>
internal sealed class RecycleBinOutput
{
    public required IncrementalValueProvider<ImmutableArray<ActionModel>> Actions { get; init; }
    public required IncrementalValueProvider<ImmutableArray<EndpointModel>> Endpoints { get; init; }
    public required IncrementalValueProvider<ImmutableArray<JobModel>> Jobs { get; init; }
    public required IncrementalValueProvider<EquatableArray<ShapeSourceModel>> EngineSources { get; init; }
}
