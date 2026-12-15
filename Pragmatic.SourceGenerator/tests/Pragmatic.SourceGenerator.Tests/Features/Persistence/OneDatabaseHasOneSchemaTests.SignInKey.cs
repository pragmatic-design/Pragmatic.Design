using Microsoft.CodeAnalysis;
using Pragmatic.Migrations.Schema;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     A user created on its first sign-in (<c>IProvisionedOnSignIn</c>, #1171) has a unique index on its key in the schema the migrator
///     applies, on either engine: what refuses the second of two first requests for one subject.
/// </summary>
public partial class OneDatabaseHasOneSchemaTests
{
    private const string ProvisionedMembers = """
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Identity;
        using Pragmatic.Identity.Local;
        using Pragmatic.Persistence.Entity;

        namespace Club { [Boundary] public partial class ClubBoundary; }

        namespace Club.Entities
        {
            [Entity] [BelongsTo<Club.ClubBoundary>]
            [PragmaticUser(MatchClaim = "sub")]
            public partial class Member : IEntity, IProvisionedOnSignIn<Member>
            {
                public LocalIdentity? Credentials { get; set; }

                public static Member Provision(ExternalSignIn signIn)
                    => new() { Credentials = new LocalIdentity { ExternalIdentityKey = signIn.IdentityKey } };
            }
        }
        """;

    private static readonly MetadataReference[] IdentityLibraries =
    [
        MetadataReference.CreateFromFile(typeof(global::Pragmatic.Identity.Local.LocalIdentity).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(global::Pragmatic.Identity.IdentityRecord).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(global::Pragmatic.Identity.IProvisionedOnSignIn<>).Assembly.Location),
    ];

    private static IndexSchema SignInKeyIndex(SchemaVersion schema, string table)
        => schema.Tables.Single(t => t.Name == table).Indexes.Single(i => i.Columns.Any(c => c.Contains("xternal", StringComparison.Ordinal)
                                                                                         || c.Contains("external", StringComparison.Ordinal)));

    [Fact]
    public void AProvisionedUser_HasAUniqueIndexOnItsKey_OnEfCore()
    {
        var output = Run([ProvisionedMembers, EfCoreGate, PostgreSql, Host], IdentityLibraries);

        var index = SignInKeyIndex(Read(Generated(output, "_Infra.Persistence.SchemaMetadata.g.cs")), "Members");
        index.Columns.Should().Equal("Credentials_ExternalIdentityKey");
        index.IsUnique.Should().BeTrue();
        index.Filter.Should().BeNull("PostgreSQL does not compare nulls: users with no identity record do not collide");
    }

    /// <summary>SQL Server counts null as a value in a unique index: the index holds the rows that have a key.</summary>
    [Fact]
    public void AProvisionedUser_OnSqlServer_IsUniqueOverTheRowsThatHaveAKey()
    {
        var output = Run([ProvisionedMembers, SqlServerDriver, SqlBridge, Host], IdentityLibraries);

        var index = SignInKeyIndex(Read(Generated(output, "_Infra.Persistence.SchemaMetadata.g.cs")), "Members");
        index.IsUnique.Should().BeTrue();
        index.Filter.Should().Be("\"Credentials_ExternalIdentityKey\" IS NOT NULL");
    }

    [Fact]
    public void AProvisionedUser_UnderSnakeCase_IndexesTheRenamedColumn()
    {
        var output = Run([ProvisionedMembers, EfCoreGate, PostgreSql, Host], IdentityLibraries, SnakeCase);

        var schema = Read(Generated(output, "_Infra.Persistence.SchemaMetadata.g.cs"));
        var table = schema.Tables.Single(t => t.Name == "members");
        var index = SignInKeyIndex(schema, "members");
        table.Columns.Select(c => c.Name).Should().Contain(index.Columns.Single(), "the index names the column the table has");
    }
}
