using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Pragmatic.Internationalization.Context;
using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.EFCore.Extensions;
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

    /// <summary>The sort key as the generator writes it for <c>[Sort(MapTo = "Segment", ByLabel = true)]</c>: one language of the label, in SQL.</summary>
    private static readonly Expression<Func<Guest, string?>> LabelKey = guest => OptionLabels.Table<GuestOption>()
        .Where(option => option.Set == "segment" && option.Key == guest.Segment)
        .Select(option => OptionLabels.Text(option.Label, OptionLabels.Culture))
        .FirstOrDefault();

    // "vip" is VIP / Cliente VIP and "std" Basic / Standard: the two languages order them opposite ways, so a sort in the wrong language, or
    // by the key, gives a wrong order. The guests without a label (no segment, a key not listed) come first, as SQLite orders a null.
    [Theory]
    [InlineData("en", new[] { "2-bob", "3-cyd", "4-dan", "1-ada" })]
    [InlineData("it", new[] { "2-bob", "3-cyd", "1-ada", "4-dan" })]
    [InlineData("it-IT", new[] { "2-bob", "3-cyd", "1-ada", "4-dan" })]
    [InlineData("fr", new[] { "2-bob", "3-cyd", "4-dan", "1-ada" })]
    public void A_sort_by_label_orders_by_the_label_in_the_callers_language(string culture, string[] expected)
    {
        AddStandardGuest();
        using var db = Open("a");

        var names = db.Guests.OrderBy(OptionLabels.InCulture(LabelKey, culture)).ThenBy(g => g.Name).Select(g => g.Name).ToList();
        names.Should().Equal(expected);
    }

    [Theory]
    [InlineData("it", "Cliente", new[] { "1-ada" })]
    [InlineData("en", "Cliente", new string[0])]
    [InlineData("en", "Bas", new[] { "4-dan" })]
    public void A_filter_on_the_label_matches_it_in_the_callers_language(string culture, string text, string[] expected)
    {
        AddStandardGuest();
        using var db = Open("a");
        Expression<Func<Guest, bool>> matches = guest => OptionLabels.Table<GuestOption>()
            .Where(option => option.Set == "segment" && option.Key == guest.Segment)
            .Select(option => OptionLabels.Text(option.Label, OptionLabels.Culture))
            .FirstOrDefault()!.Contains(text);

        var names = db.Guests.Where(OptionLabels.InCulture(matches, culture)).OrderBy(g => g.Name).Select(g => g.Name).ToList();

        names.Should().Equal(expected);
    }

    /// <summary>
    ///     A generated sort binds the caller's order (<see cref="OptionLabels.InCallersCulture{T, TResult}" />): the content language, not the
    ///     interface's (#1141). An English interface over Italian content sorts by the Italian labels.
    /// </summary>
    [Fact]
    public void A_generated_sort_orders_by_the_content_language_not_the_interfaces()
    {
        AddStandardGuest();

        var names = InContext(Context("en", content: "it"), () =>
        {
            using var db = Open("a");
            return db.Guests.OrderBy(OptionLabels.InCallersCulture(LabelKey)).ThenBy(g => g.Name).Select(g => g.Name).ToList();
        });

        names.Should().Equal(["2-bob", "3-cyd", "1-ada", "4-dan"]);
    }

    /// <summary>
    ///     A label translated in none of the caller's languages sorts by a supported culture's, the first in ordinal order (#1141): what the
    ///     response shows for it (<see cref="LocalizedString.Get(string)" /> takes any translation last), not a row without a label.
    /// </summary>
    [Fact]
    public void A_label_outside_the_callers_languages_sorts_by_a_supported_cultures()
    {
        using (var seed = Open("a"))
        {
            seed.Options.Add(new GuestOption { TenantId = "a", Set = "segment", Key = "de", Label = LocalizedString.From(("de", "Zzz nur Deutsch")) });
            seed.Guests.Add(new Guest { Name = "5-eva", Segment = "de" });
            seed.SaveChanges();
        }

        var names = InContext(Context("fr", content: null, supported: ["en", "it", "de", "fr"]), () =>
        {
            using var db = Open("a");
            return db.Guests.OrderBy(OptionLabels.InCallersCulture(LabelKey)).ThenBy(g => g.Name).Select(g => g.Name).ToList();
        });

        // fr → en (VIP) for ada; de ("Zzz nur Deutsch") for eva, after it. Read as no label, eva would come first, with the unlabelled rows.
        names.Should().Equal(["2-bob", "3-cyd", "1-ada", "5-eva"]);
    }

    private static I18NContext Context(string ui, string? content, string[]? supported = null) => I18NContext.FromConfig(new I18NConfig
    {
        DefaultUICulture = CultureCode.FromString(ui),
        DefaultContentCulture = content is null ? default(CultureCode?) : CultureCode.FromString(content),
        SupportedCultures = supported?.Select(CultureCode.FromString).ToList(),
    });

    private void AddStandardGuest()
    {
        using var db = Open("a");
        db.Options.Add(new GuestOption { TenantId = "a", Set = "segment", Key = "std", Label = LocalizedString.From(("en", "Basic"), ("it", "Standard")) });
        db.Guests.Add(new Guest { Name = "4-dan", Segment = "std" });
        db.SaveChanges();
    }

    private List<(string, string?)> Read(string tenant)
    {
        using var db = Open(tenant);
        return db.Guests.OrderBy(g => g.Name).Select(Projection).AsEnumerable().Select(r => (r.Name, r.SegmentLabel)).ToList();
    }

    private static T InCulture<T>(string culture, Func<T> read) => InContext(I18NContext.ForCulture(culture), read);

    private static T InContext<T>(I18NContext context, Func<T> read)
    {
        var before = I18NContext.Current;
        I18NContext.Current = context;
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
        => new((DbContextOptions<GuestContext>)new DbContextOptionsBuilder<GuestContext>().UseSqlite(_connection).UseOptionLabels().Options, tenant);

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
