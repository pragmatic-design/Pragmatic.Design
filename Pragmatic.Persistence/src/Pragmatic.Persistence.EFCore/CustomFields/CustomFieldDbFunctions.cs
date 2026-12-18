using System.Data;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.EFCore.CustomFields;

/// <summary>
///     Translates the reads of <see cref="JsonKeyReads" /> into the provider's JSON read, so a query filters and sorts on a key of the
///     custom field column known only at runtime (#1135). Called by the generated <c>OnModelCreating</c> of a context mapping a
///     <c>[HasCustomFields]</c> entity.
/// </summary>
/// <remarks>
///     <list type="table">
///         <item><term>PostgreSQL</term><description><c>jsonb_extract_path_text(column, @id)</c>, the column being <c>jsonb</c></description></item>
///         <item><term>SQL Server</term><description><c>JSON_VALUE(column, @path)</c></description></item>
///         <item><term>SQLite</term><description><c>json_extract(column, @path)</c></description></item>
///     </list>
///     A number is the text cast to the provider's double, so it sorts as a number (9 before 10); a boolean is cast to the provider's boolean.
///     Measured on the three providers by <c>ARuntimeFieldKeyIsQueriedInTheDatabase</c>. Another provider registers nothing, and a query on a
///     custom field fails there as EF Core fails a method it cannot translate.
/// </remarks>
public static class CustomFieldDbFunctions
{
    /// <summary>Registers the translations of <see cref="JsonKeyReads" /> for the provider named <paramref name="providerName" />.</summary>
    public static ModelBuilder HasCustomFieldFunctions(this ModelBuilder modelBuilder, string? providerName)
    {
        Ensure.Ensure.ThrowIfNull(modelBuilder);
        if (Dialect(providerName) is not { } dialect)
            return modelBuilder;

        Register(modelBuilder.HasDbFunction(() => JsonKeyReads.Text(default, default!, default!)), dialect,
            (args, read) => read(args));
        Register(modelBuilder.HasDbFunction(() => JsonKeyReads.Number(default, default!, default!)), dialect,
            (args, read) => new SqlUnaryExpression(ExpressionType.Convert, read(args), typeof(double), dialect.Number));
        Register(modelBuilder.HasDbFunction(() => JsonKeyReads.Boolean(default, default!, default!)), dialect,
            (args, read) => new SqlUnaryExpression(ExpressionType.Convert, read(args), typeof(bool), dialect.Boolean));
        return modelBuilder;
    }

    private static void Register(Microsoft.EntityFrameworkCore.Metadata.Builders.DbFunctionBuilder function, JsonDialect dialect,
        Func<IReadOnlyList<SqlExpression>, Func<IReadOnlyList<SqlExpression>, SqlExpression>, SqlExpression> translate)
    {
        function.HasParameter("json").HasStoreType(dialect.Column);
        function.HasTranslation(args => translate(args, dialect.Read));
    }

    private static JsonDialect? Dialect(string? providerName) => providerName switch
    {
        _ when providerName is null => null,
        _ when providerName.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) => new JsonDialect(
            "jsonb", "jsonb_extract_path_text", Key: 1, new StringTypeMapping("text", DbType.String),
            new DoubleTypeMapping("double precision", DbType.Double), new PostgresBoolean()),
        _ when providerName.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) => new JsonDialect(
            "nvarchar(max)", "JSON_VALUE", Key: 2, new StringTypeMapping("nvarchar(4000)", DbType.String, unicode: true),
            new DoubleTypeMapping("float", DbType.Double), new BoolTypeMapping("bit", DbType.Boolean)),
        _ when providerName.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) => new JsonDialect(
            "TEXT", "json_extract", Key: 2, new StringTypeMapping("TEXT", DbType.String),
            new DoubleTypeMapping("REAL", DbType.Double), new BoolTypeMapping("INTEGER", DbType.Boolean)),
        _ => null,
    };

    /// <summary>
    ///     PostgreSQL's <c>boolean</c>, whose literals are <c>TRUE</c> and <c>FALSE</c>: the base mapping writes <c>1</c> and <c>0</c>, and
    ///     <c>boolean = integer</c> has no operator there (measured: 42883 on <c>== true</c>).
    /// </summary>
    private sealed class PostgresBoolean : BoolTypeMapping
    {
        public PostgresBoolean() : base("boolean", System.Data.DbType.Boolean)
        {
        }

        private PostgresBoolean(RelationalTypeMappingParameters parameters) : base(parameters)
        {
        }

        protected override RelationalTypeMapping Clone(RelationalTypeMappingParameters parameters) => new PostgresBoolean(parameters);

        protected override string GenerateNonNullSqlLiteral(object value) => (bool)value ? "TRUE" : "FALSE";
    }

    /// <summary>A provider's JSON read: the function, which argument locates the key (1 the id, 2 the path), and the type of each result.</summary>
    private sealed record JsonDialect(string Column, string Function, int Key, RelationalTypeMapping Text, RelationalTypeMapping Number,
        RelationalTypeMapping Boolean)
    {
        // ⚠️ The arguments do not propagate nullability: with them propagating EF Core rewrites "value IS NOT NULL" into "column IS NOT NULL
        // AND @key IS NOT NULL", which keeps a row whose JSON lacks the key. Measured on the three providers.
        public SqlExpression Read(IReadOnlyList<SqlExpression> args)
            => new SqlFunctionExpression(Function, [args[0], args[Key]], nullable: true, argumentsPropagateNullability: [false, false], typeof(string), Text);
    }
}
