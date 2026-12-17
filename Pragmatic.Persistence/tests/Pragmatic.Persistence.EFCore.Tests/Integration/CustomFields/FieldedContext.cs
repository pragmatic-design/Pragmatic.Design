using System.Data;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary>
///     The custom field column and its two reads, translated per provider by hand, as the generator would emit them for EF Core:
/// </summary>
/// <remarks>
///     <list type="table">
///         <item><term>PostgreSQL</term><description><c>jsonb_extract_path_text(Fields, @key)</c>, a <c>jsonb</c> column</description></item>
///         <item><term>SQL Server</term><description><c>JSON_VALUE(Fields, @path)</c>, an <c>nvarchar(max)</c> column</description></item>
///         <item><term>SQLite</term><description><c>json_extract(Fields, @path)</c>, a <c>TEXT</c> column</description></item>
///     </list>
///     The number is the text cast to the provider's double, so it sorts as a number (9 before 10).
/// </remarks>
public sealed class FieldedContext(DbContextOptions<FieldedContext> options, FieldedProvider provider) : DbContext(options)
{
    public DbSet<FieldedItem> Items => Set<FieldedItem>();

    public FieldedProvider Provider { get; } = provider;

    /// <summary>What the provider's function takes to find <paramref name="key" />: the key on PostgreSQL, a quoted JSON path elsewhere.</summary>
    public string Locate(string key) => Provider == FieldedProvider.PostgreSql
        ? key
        : "$.\"" + key.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FieldedItem>(e =>
        {
            e.ToTable("FieldedItems");
            e.HasKey(x => x.Id);
            e.Property(x => x.Fields).HasColumnType(Provider switch
            {
                FieldedProvider.PostgreSql => "jsonb",
                FieldedProvider.SqlServer => "nvarchar(max)",
                _ => "TEXT",
            });
        });

        var (function, text, number) = Provider switch
        {
            FieldedProvider.PostgreSql => ("jsonb_extract_path_text", new StringTypeMapping("text", DbType.String), new DoubleTypeMapping("double precision", DbType.Double)),
            FieldedProvider.SqlServer => ("JSON_VALUE", new StringTypeMapping("nvarchar(4000)", DbType.String, unicode: true), new DoubleTypeMapping("float", DbType.Double)),
            _ => ("json_extract", new StringTypeMapping("TEXT", DbType.String), new DoubleTypeMapping("REAL", DbType.Double)),
        };

        modelBuilder.HasDbFunction(() => CustomFieldSql.Text(default, default!))
            .HasTranslation(args => Value(function, args, text));
        modelBuilder.HasDbFunction(() => CustomFieldSql.Number(default, default!))
            .HasTranslation(args => new SqlUnaryExpression(ExpressionType.Convert, Value(function, args, text), typeof(double), number));
    }

    // ⚠️ The arguments do not propagate nullability: with [true, true] EF Core rewrites "value IS NOT NULL" into "Fields IS NOT NULL
    // AND @key IS NOT NULL", which keeps a row whose JSON lacks the key. A JSON read is null for a missing key, not only for a null
    // document. Measured: the presence filters fail on all three providers with [true, true].
    private static SqlFunctionExpression Value(string function, IReadOnlyList<SqlExpression> args, RelationalTypeMapping text)
        => new(function, args, nullable: true, argumentsPropagateNullability: [false, false], typeof(string), text);
}
