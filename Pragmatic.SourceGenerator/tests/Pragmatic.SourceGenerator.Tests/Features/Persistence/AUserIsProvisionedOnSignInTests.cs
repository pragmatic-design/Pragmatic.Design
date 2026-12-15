using Microsoft.CodeAnalysis;
using Pragmatic.Actions.Attributes;
using Pragmatic.Identity;
using Pragmatic.Identity.Local;
using Pragmatic.Persistence.Entity;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     A <c>[PragmaticUser]</c> entity that implements <c>IProvisionedOnSignIn&lt;TSelf&gt;</c> gets its
///     <c>{User}.SignInProvisioner</c>, a specification that finds it by its key, a unique index on that key, and the
///     resolver goes through the provisioner (#1171). One that does not implement it gets none of them.
/// </summary>
/// <remarks>
///     The shape is what these tests read; the effect, one user for two first requests that meet, is proved on the
///     Showcase's host over PostgreSQL (<c>AUserIsProvisionedOnTheFirstSignInTests</c>).
/// </remarks>
public class AUserIsProvisionedOnSignInTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<IEntity>(),
        GeneratorTestHelper.FromType<EntityAttribute>(),
        GeneratorTestHelper.FromType<BoundaryAttribute>(),
        GeneratorTestHelper.FromType<PragmaticUserAttribute>(),
        GeneratorTestHelper.FromType<LocalIdentity>(),
        GeneratorTestHelper.FromType<IdentityRecord>(),
        GeneratorTestHelper.FromType<Pragmatic.Result.Database.DbConflictError>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
        GeneratorTestHelper.FromType<Microsoft.EntityFrameworkCore.DbContext>(),
        GeneratorTestHelper.FromType<Microsoft.Extensions.DependencyInjection.FromKeyedServicesAttribute>()
    ];

    /// <summary>Marks the compilation as referencing Composition — what registers services at all.</summary>
    private const string CompositionStub = """
        namespace Pragmatic.Composition.Hosting
        {
            public class PragmaticBuilder { }
        }
        """;

    private const string ProvisionedMember = """
        [Entity]
        [PragmaticUser(MatchClaim = "sub")]
        public partial class Member : IEntity, IProvisionedOnSignIn<Member>
        {
            public string? DisplayName { get; set; }
            public LocalIdentity? Credentials { get; set; }

            public static Member Provision(ExternalSignIn signIn)
            {
                var member = Create();
                member.DisplayName = signIn.DisplayName;
                member.Credentials = new LocalIdentity { ExternalIdentityKey = signIn.IdentityKey };
                return member;
            }
        }
        """;

    private static SourceGenRunResult Run(string user) =>
        GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Module(user), References);

    /// <summary>The same module as a host: the entity configurations and the schema the migrations apply are the host's output.</summary>
    private static SourceGenRunResult RunAsHost(string user) =>
        GeneratorTestHelper.RunGeneratorAsHost<PragmaticSourceGenerator>(Module(user) + """

            public static class Program { public static void Main() { } }
            """, References);

    private static string Module(string user) => CompositionStub + $$"""

        namespace Contoso.Accounts
        {
            using Pragmatic.Actions.Attributes;
            using Pragmatic.Identity;
            using Pragmatic.Identity.Local;
            using Pragmatic.Persistence.Entity;

            [Boundary]
            public partial class AccountsBoundary;

            {{user}}
        }
        """;

    private static string? Source(SourceGenRunResult result, string hint)
        => GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result)
            .Where(kv => kv.Key.Contains(hint))
            .Select(kv => kv.Value)
            .FirstOrDefault();

    private static IEnumerable<string> ErrorsIn(SourceGenRunResult result, string hint)
        => GeneratorTestHelper.GetCompilationErrors(result)
            .Where(d => d.Location.SourceTree?.FilePath.Contains(hint) == true)
            .Select(d => $"{d.Id}: {d.GetMessage()}");

    [Fact]
    public void AProvisionedUser_GetsAProvisioner_ThatCompiles()
    {
        var result = Run(ProvisionedMember);

        var provisioner = Source(result, "Member.SignInProvisioner");
        provisioner.Should().NotBeNull();
        provisioner!.Should().Contain("users.FirstOrDefaultAsync(global::Contoso.Accounts.MemberSpecifications.BySignInKey(signIn.IdentityKey), ct)",
            "the user is found through a specification, which every engine serves");
        provisioner.Should().Contain("global::Contoso.Accounts.Member.Provision(signIn)", "a missing user is created by the entity's own declaration");
        provisioner.Should().Contain("unitOfWork.Detach(created);",
            "the insert the unique index refused is forgotten, or the action's save would try it again");
        Source(result, "Member.Specs").Should().Contain("e => e.Credentials!.ExternalIdentityKey == key");
        ErrorsIn(result, "Member.SignInProvisioner").Should().BeEmpty();
    }

    [Fact]
    public void TheProvisioner_IsRegistered_ForTheResolverAndForTheStartupStep()
    {
        var registration = Source(Run(ProvisionedMember), "_Infra.DI.ServiceRegistration");

        registration.Should().Contain(
            "services.TryAddScoped<global::Pragmatic.Identity.ISignInProvisioner<global::Contoso.Accounts.Member>, global::Contoso.Accounts.Member.SignInProvisioner>();");
        registration.Should().Contain(
            "ServiceDescriptor.Scoped<global::Pragmatic.Identity.ISignInProvisioner, global::Pragmatic.Identity.SignInProvisioning<global::Contoso.Accounts.Member>>()",
            "the step runs every provisioner of the host, so each one is added, not tried");
    }

    [Fact]
    public void TheResolver_GoesThroughTheProvisioner()
    {
        Source(Run(ProvisionedMember), "Member.Resolver").Should().Contain("await provisioner.FindOrProvisionAsync(ct)",
            "the resolver answers the user the provisioner created, whichever runs first in the request");
    }

    /// <remarks>The schema the migrator applies carries the same index: <c>OneDatabaseHasOneSchemaTests.SignInKey</c>.</remarks>
    [Fact]
    public void TheKey_IsUniqueInTheEntityConfiguration()
    {
        Source(RunAsHost(ProvisionedMember), "EntityConfig.").Should().Contain(
            "builder.OwnsOne(e => e.Credentials, owned => owned.HasIndex(i => i.ExternalIdentityKey).IsUnique());",
            "two first requests for one subject cannot write two users");
    }

    /// <summary>The control: a user that does not opt in gets no provisioner, and its key no index.</summary>
    [Fact]
    public void AUserThatDoesNotOptIn_GetsNoProvisioner_AndNoIndex()
    {
        const string member = """
            [Entity]
            [PragmaticUser(MatchClaim = "sub")]
            public partial class Member : IEntity
            {
                public LocalIdentity? Credentials { get; set; }
            }
            """;
        var module = Run(member);
        var host = RunAsHost(member);

        Source(module, "Member.SignInProvisioner").Should().BeNull();
        Source(module, "Member.Resolver").Should().NotContain("provisioner");
        Source(host, "EntityConfig.").Should().Contain("builder.OwnsOne(e => e.Credentials);");
    }

    /// <summary>A provisioned user is found by the key a sign-in carries; matched by anything else it is refused (PRAG1017).</summary>
    [Fact]
    public void AProvisionedUserMatchedByAnotherClaim_IsReported()
    {
        var result = Run("""
            [Entity]
            [PragmaticUser(MatchClaim = "email", MatchProperty = "Email")]
            public partial class Member : IEntity, IProvisionedOnSignIn<Member>
            {
                public string? Email { get; set; }

                public static Member Provision(ExternalSignIn signIn) => Create();
            }
            """);

        GeneratorTestHelper.HasDiagnostic(result, "PRAG1017").Should().BeTrue();
        Source(result, "Member.SignInProvisioner").Should().BeNull();
    }
}
