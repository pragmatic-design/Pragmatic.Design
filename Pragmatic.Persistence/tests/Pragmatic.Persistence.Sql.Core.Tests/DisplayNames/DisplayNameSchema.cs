using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Pragmatic.Persistence.Sql.Functions;

namespace Pragmatic.Persistence.Sql.Core.Tests.DisplayNames;

/// <summary>
///     The tables of the display name tests, written by hand per dialect and named for one test: customers (a localized name), their orders (the
///     named entity: a tenant, a category, a year, a date, custom fields) and the orders' lines; the pattern table beside them.
/// </summary>
internal sealed class DisplayNameSchema(SqlDialect dialect, DbConnection connection)
{
    private readonly string _run = "dn" + Guid.NewGuid().ToString("N")[..6];

    public string Customers => _run + "_Customers";
    public string Orders => _run + "_Orders";
    public string Lines => _run + "_Lines";
    public string Patterns => _run + "_Patterns";

    /// <summary>
    ///     The order's map: the tokens of a pattern on an order, its default pattern's parts <paramref name="defaultParts" /> (null for the key).
    ///     Parts are written as <c>DisplayNamePatterns.ToJson</c> writes them; this suite does not reference Pragmatic.Persistence.
    /// </summary>
    public SqlDisplayNameMap Map(string? defaultParts = null)
        => new("Order", Orders, "Id", "DisplayName", Patterns,
        [
            new SqlDisplayNameToken("Code", SqlDisplayNameTokenKind.Text, "Code"),
            new SqlDisplayNameToken("Year", SqlDisplayNameTokenKind.Number, "Year"),
            new SqlDisplayNameToken("Placed", SqlDisplayNameTokenKind.Date, "Placed"),
            new SqlDisplayNameToken("Customer.Name", SqlDisplayNameTokenKind.Localized, "Name", Customers, "Id", "CustomerId"),
            new SqlDisplayNameToken("Customer.Code", SqlDisplayNameTokenKind.Text, "Code", Customers, "Id", "CustomerId"),
            new SqlDisplayNameToken("Lines.Count", SqlDisplayNameTokenKind.Count, "", Lines, null, "OrderId"),
        ], tenant: "TenantId", patternsByTenant: true, category: "CategoryId", customFields: "Fields", defaultParts: defaultParts);

    public async Task CreateAsync()
    {
        var (key, text, json, date) = dialect switch
        {
            SqlDialect.Sqlite => ("INTEGER", "TEXT", "TEXT", "TEXT"),
            SqlDialect.PostgreSql => ("integer", "text", "text", "date"),
            SqlDialect.SqlServer => ("int", "nvarchar(200)", "nvarchar(max)", "date"),
            SqlDialect.MySql => ("int", "varchar(200)", "text", "date"),
            _ => ("NUMBER(10)", "VARCHAR2(200)", "VARCHAR2(4000)", "DATE"),
        };
        await ExecAsync($"CREATE TABLE {Q(Customers)} ({Q("Id")} {key} PRIMARY KEY, {Q("Code")} {text}, {Q("Name")} {json})");
        await ExecAsync($"CREATE TABLE {Q(Orders)} ({Q("Id")} {key} PRIMARY KEY, {Q("TenantId")} {text}, {Q("Code")} {text}, {Q("Year")} {key}, {Q("Placed")} {date}, "
                        + $"{Q("CategoryId")} {text}, {Q("CustomerId")} {key}, {Q("Fields")} {json}, {Q("DisplayName")} {json})");
        await ExecAsync($"CREATE TABLE {Q(Lines)} ({Q("Id")} {key} PRIMARY KEY, {Q("OrderId")} {key})");
        await ExecAsync($"CREATE TABLE {Q(Patterns)} ({Q("TenantId")} {text}, {Q("EntityType")} {text}, {Q("Category")} {text}, {Q("Language")} {text}, {Q("Parts")} {json})");
    }

    public async Task DropAsync(SqlDisplayNameMap map)
    {
        foreach (var drop in SqlDisplayName.DropTriggers(dialect, map))
            await ExecAsync(drop);
        foreach (var table in new[] { Lines, Orders, Customers, Patterns })
            await ExecAsync($"DROP TABLE {Q(table)}");
    }

    public Task CustomerAsync(int id, string code, string name)
        => ExecAsync($"INSERT INTO {Q(Customers)} ({Q("Id")}, {Q("Code")}, {Q("Name")}) VALUES ({id}, '{code}', '{name}')");

    public Task OrderAsync(int id, string tenant, string code, int? year, string? placed, string? category, int customer, string fields)
    {
        var day = placed is null ? "NULL" : dialect is SqlDialect.Sqlite or SqlDialect.SqlServer ? $"'{placed}'" : $"DATE '{placed}'";
        return ExecAsync($"INSERT INTO {Q(Orders)} ({Q("Id")}, {Q("TenantId")}, {Q("Code")}, {Q("Year")}, {Q("Placed")}, {Q("CategoryId")}, {Q("CustomerId")}, {Q("Fields")}) "
                         + $"VALUES ({id}, '{tenant}', '{code}', {(year?.ToString(CultureInfo.InvariantCulture) ?? "NULL")}, {day}, {(category is null ? "NULL" : $"'{category}'")}, {customer}, '{fields}')");
    }

    public Task LineAsync(int id, int order)
        => ExecAsync($"INSERT INTO {Q(Lines)} ({Q("Id")}, {Q("OrderId")}) VALUES ({id}, {order})");

    /// <summary>A pattern row, its parts JSON as <c>DisplayNamePatterns.ToJson</c> writes it.</summary>
    public Task PatternAsync(string tenant, string? category, string language, string parts)
        => ExecAsync($"INSERT INTO {Q(Patterns)} ({Q("TenantId")}, {Q("EntityType")}, {Q("Category")}, {Q("Language")}, {Q("Parts")}) "
                     + $"VALUES ('{tenant}', 'Order', {(category is null ? "NULL" : $"'{category}'")}, '{language}', '{(dialect == SqlDialect.MySql ? parts.Replace("\\", "\\\\") : parts).Replace("'", "''")}')");

    /// <summary>Every order's name, per language, by key.</summary>
    public async Task<Dictionary<int, Dictionary<string, string>>> NamesAsync()
    {
        var names = new Dictionary<int, Dictionary<string, string>>();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Q("Id")}, {Q("DisplayName")} FROM {Q(Orders)}";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var id = Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture);
            names[id] = reader.IsDBNull(1) ? [] : JsonSerializer.Deserialize<Dictionary<string, string?>>(reader.GetString(1))!
                .ToDictionary(p => p.Key, p => p.Value ?? "");
        }

        return names;
    }

    public async Task<object?> ScalarAsync(string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var value = await command.ExecuteScalarAsync();
        return value is DBNull ? null : value;
    }

    public async Task ExecAsync(string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        try
        {
            await command.ExecuteNonQueryAsync();
        }
        catch (DbException e)
        {
            throw new InvalidOperationException($"{dialect}: {e.Message}\n{sql}", e);
        }
    }

    public string Q(string name) => SqlDialects.Quote(dialect, name);
}
