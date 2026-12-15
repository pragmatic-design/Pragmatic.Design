using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Templates;

namespace Pragmatic.SourceGenerator.Features.Persistence;

/// <summary>
///     The <c>{User}.SignInProvisioner</c> of each <c>[PragmaticUser]</c> entity that implements <c>IProvisionedOnSignIn&lt;TSelf&gt;</c>
///     (#1171): written, and described to Composition for registration.
/// </summary>
/// <remarks>
///     Part of Persistence and not of Identity, as the local identity store is: the provisioner saves through the boundary's unit of work,
///     and the boundary an entity belongs to is resolved here.
/// </remarks>
internal static class SignInProvisionerFeature
{
    /// <summary>Writes the provisioners and returns their registrations, for the <c>generatedServices</c> channel.</summary>
    public static IncrementalValueProvider<EquatableArray<Composition.Models.ServiceModel>> Register(
        IncrementalGeneratorInitializationContext context,
        IncrementalValueProvider<ImmutableArray<EntityMetadataModel>> entities,
        IncrementalValueProvider<DetectedFeatures> features)
    {
        var provisioned = entities.Combine(features)
            .Select(static (input, _) => new EquatableArray<EntityMetadataModel>(ProvisionedUsers(input.Left, input.Right)));

        context.RegisterSourceOutputSafe(provisioned, static (ctx, users) =>
        {
            foreach (var user in users)
            {
                var artifact = new SignInProvisionerTemplate(user).RenderOutput();
                if (!artifact.IsEmpty)
                    ctx.AddSource(artifact);
            }
        });

        return provisioned.Select(static (users, _) => Services(users));
    }

    /// <summary>The users that get a provisioner: local, valid, opted in, persisted by an engine.</summary>
    private static ImmutableArray<EntityMetadataModel> ProvisionedUsers(ImmutableArray<EntityMetadataModel> entities, DetectedFeatures features)
    {
        if (!PersistenceEngineMarker.AnyReferenced(features) || entities.IsDefaultOrEmpty)
            return ImmutableArray<EntityMetadataModel>.Empty;

        return entities
            .Where(e => e.IsValid && !e.IsFromReference && !string.IsNullOrEmpty(e.SignInKey) && PersistenceEngineMarker.HasEngine(e, features))
            .ToImmutableArray();
    }

    /// <summary>
    ///     Per user, the scoped <c>ISignInProvisioner&lt;TUser&gt;</c>, and the scoped <c>ISignInProvisioner</c> the startup step runs, which
    ///     forwards to the first: one instance per scope answers both, so the step's user is the resolver's.
    /// </summary>
    private static EquatableArray<Composition.Models.ServiceModel> Services(EquatableArray<EntityMetadataModel> users)
    {
        var services = ImmutableArray.CreateBuilder<Composition.Models.ServiceModel>();

        foreach (var user in users)
        {
            var entity = $"global::{user.FullTypeName}";
            var typed = $"global::Pragmatic.Identity.ISignInProvisioner<{entity}>";

            services.Add(new Composition.Models.ServiceModel
            {
                Namespace = user.Namespace,
                TypeName = SignInProvisionerTemplate.ClassName,
                FullTypeName = $"{entity}.{SignInProvisionerTemplate.ClassName}",
                ServiceTypeName = typed,
                Lifetime = "Scoped",
                AsSelf = false,
                // Registered by the host, and this description has to say so: a dependency built from names has no symbol to read
                // [ProvidedByHost] from.
                Dependencies = ImmutableArray.Create(
                    new Composition.Models.DependencyModel
                    {
                        TypeName = "ICurrentUser",
                        FullTypeName = "global::Pragmatic.Identity.ICurrentUser",
                        IsOptional = false,
                        IsProvidedByHost = true,
                        ProvidedByHostLifetime = "Scoped"
                    },
                    new Composition.Models.DependencyModel
                    {
                        TypeName = "IRepository",
                        FullTypeName = $"global::Pragmatic.Persistence.Repository.IRepository<{entity}>",
                        IsOptional = false,
                        IsProvidedByHost = true,
                        ProvidedByHostLifetime = "Scoped"
                    },
                    new Composition.Models.DependencyModel
                    {
                        TypeName = "IUnitOfWork",
                        FullTypeName = "global::Pragmatic.Persistence.Repository.IUnitOfWork",
                        IsOptional = false,
                        Key = user.BoundaryTypeFullName,
                        IsProvidedByHost = true,
                        ProvidedByHostLifetime = "Scoped"
                    })
            });

            services.Add(new Composition.Models.ServiceModel
            {
                Namespace = "Pragmatic.Identity",
                TypeName = "SignInProvisioning",
                FullTypeName = $"global::Pragmatic.Identity.SignInProvisioning<{entity}>",
                ServiceTypeName = "global::Pragmatic.Identity.ISignInProvisioner",
                Lifetime = "Scoped",
                AsSelf = false,
                IsMultiple = true,
                Dependencies = ImmutableArray.Create(
                    new Composition.Models.DependencyModel
                    {
                        TypeName = "ISignInProvisioner",
                        FullTypeName = typed,
                        IsOptional = false
                    })
            });
        }

        return services.ToImmutable();
    }
}
