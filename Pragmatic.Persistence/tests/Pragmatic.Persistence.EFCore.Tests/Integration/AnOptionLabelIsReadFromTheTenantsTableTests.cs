using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Pragmatic.Internationalization.Context;
using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.EFCore.Interceptors;
using Pragmatic.Persistence.OptionSets;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Persistence.EFCore.Tests.Integration;

/// <summary>
///     The label of an option kept in the tenant's table, read in the query that reads the row: the projection names the table with
///     <see cref="OptionLabels.Table{TOption}" />, and <see cref="OptionTableQueryInterceptor" /> puts the context's table there, under its
///     filters. Two tenants hold the same key with different labels, so a subquery that ignored the tenant would read either.
/// </summary>
public sealed class AnOptionLabelIsReadFromTheTenantsTableTests : IDisposable
{
    /// <summary>The projection as the generator writes it for <c>[OptionLabel("Segment")]</c> over <c>[TenantOptions("segment")]</c>.</summary>
    private static readonly Expression<Func<Guest, GuestRow>> Projection = entity => new GuestRow
    {
        Name = entity.Name,
        SegmentLabel = OptionLabels.Read(OptionLabels.Table<GuestOption>()
            .Where(option => option.Set == "segment" && option.Key == entity.Segment)
            .Select(option => option.Label)
            .FirstOrDefault()),
    };

    private readonly Microsoft.Data.Sqlite.SqliteConnection _connection = new("DataSource=:memory:");

    public AnOptionLabelIsReadFromTheTenantsTableTests()
    {
        _connection.Open();
        using var db = Open("a");
        db.Database.EnsureCreated();
        db.Options.AddRange(
            new GuestOption { TenantId = "a", Set = "segment", Key = "vip", Label = LocalizedString.From(("en", "VIP"), ("it", "Cliente VIP")) },
            new GuestOption { TenantId = "b", Set = "segment", Key = "vip", Label = LocalizedString.From(("en", "Partner"), ("it", "Partner")) },
            new GuestOption { TenantId = "a", Set = "board", Key = "vip", Label = LocalizedString.From(("en", "Another set")) });
        db.Guests.AddRange(
            new Guest { Name = "1-ada", Segment = "vip" },
            new Guest { Name = "2-bob", Segment = null },
            new Guest { Name = "3-cyd", Segment = "retired" });
        db.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Theory]
    [InlineData("en", "VIP")]
    [InlineData("it", "Cliente VIP")]
    public void The_label_is_the_tenants_in_the_callers_language(string culture, string expected)
    {
        var rows = InCulture(culture, () => Read("a"));

        rows.Should().Equal([("1-ada", expected), ("2-bob", null), ("3-cyd", null)]);
    }

    [Fact]
    public void Another_tenant_reads_its_own_label_for_the_same_key()
    {
        var rows = InCulture("en", () => Read("b"));

        rows[0].Should().Be(("1-ada", (string?)"Partner"));
    }

    /// <summary>
    ///     A context without the interceptor refuses the query as one it cannot translate, and names the table. The stand-in once held itself
    ///     as its own expression, and EF Core's printer recursed on it until the process died.
    /// </summary>
    [Fact]
    public void Without_the_interceptor_the_query_is_refused()
    {
        using var db = new GuestContext(new DbContextOptionsBuilder<GuestContext>().UseSqlite(_connection).Options, "a");

        var refused = Record.Exception(() => db.Guests.Select(Projection).ToList());

        refused.Should().BeOfType<InvalidOperationException>();
        refused!.Message.Should().Contain("OptionLabels.Table<GuestOption>()");
    }

    private List<(string, string?)> Read(string tenant)
    {
        using var db = Open(tenant);
        return db.Guests.OrderBy(g => g.Name).Select(Projection).AsEnumerable().Select(r => (r.Name, r.SegmentLabel)).ToList();
    }

    private static T InCulture<T>(string culture, Func<T> read)
    {
        var before = I18NContext.Current;
        I18NContext.Current = I18NContext.ForCulture(culture);
        try
        {
            return read();
        }
        finally
        {
            I18NContext.Current = before;
        }
    }

    private GuestContext Open(string tenant)
        => new(new DbContextOptionsBuilder<GuestContext>().UseSqlite(_connection).AddInterceptors(OptionTableQueryInterceptor.Instance).Options, tenant);

    private sealed class Guest
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string? Segment { get; set; }
    }

    private sealed class GuestOption : TenantOptionBase;

    private sealed class GuestRow
    {
        public string Name { get; set; } = "";
        public string? SegmentLabel { get; set; }
    }

    private sealed class GuestContext(DbContextOptions<GuestContext> options, string tenant) : DbContext(options)
    {
        public DbSet<Guest> Guests => Set<Guest>();
        public DbSet<GuestOption> Options => Set<GuestOption>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<GuestOption>(option =>
            {
                option.HasKey(o => o.PersistenceId);
                option.Ignore(o => o.Id);
                option.Property(o => o.Label).HasConversion(label => label.ToJson(), json => LocalizedString.FromJson(json));
                option.HasQueryFilter(o => o.TenantId == tenant);
            });
        }
    }
}
