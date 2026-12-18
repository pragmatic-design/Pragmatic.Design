using System.Collections.Generic;
using System.Linq;

namespace Pragmatic.Persistence.Sql.Functions;

/// <summary>
///     The triggers that keep a name right when a table a token reads changes: on a direct parent, when a column a token reads is updated, the
///     names of its children; on a direct child table, when a row is added, removed or moved to another parent, the names of the parents it
///     counts in. They run in the writing transaction, whoever writes (the application, a bulk statement, SQL written by hand).
/// </summary>
/// <remarks>
///     A trigger never fires on a name column, so a name written by one never starts another. On Oracle, where a row trigger may not read the
///     table it fires on and the name reads the parent, the keys are kept by a compound trigger and the names written after the statement.
/// </remarks>
#if PRAGMATIC_SOURCE_GENERATOR
internal
#else
public
#endif
    static partial class SqlDisplayName
{
    /// <summary>The statements that create the triggers, after <see cref="DropTriggers" />'s: what a migration runs once.</summary>
    public static IReadOnlyList<string> Triggers(SqlDialect dialect, SqlDisplayNameMap map, string culture)
    {
        var statements = new List<string>();
        foreach (var parent in Parents(map))
        {
            var name = TriggerName(map, parent.Table, "p");
            var columns = parent.Columns;
            string For(string key) => Update(dialect, map, culture, $"{RowOf(dialect, map)}.{Q(dialect, parent.ForeignKey)} = {key}");
            statements.AddRange(dialect switch
            {
                SqlDialect.PostgreSql => Postgres(dialect, name, parent.Table, $"AFTER UPDATE OF {string.Join(", ", columns.Select(c => Q(dialect, c)))}",
                    $"{For($"NEW.{Q(dialect, parent.Key)}")};"),
                SqlDialect.Sqlite =>
                [
                    $"CREATE TRIGGER {Q(dialect, name)} AFTER UPDATE OF {string.Join(", ", columns.Select(c => Q(dialect, c)))} ON {Q(dialect, parent.Table)} BEGIN {For($"NEW.{Q(dialect, parent.Key)}")}; END",
                ],
                SqlDialect.SqlServer =>
                [
                    $"CREATE OR ALTER TRIGGER {Q(dialect, name)} ON {Q(dialect, parent.Table)} AFTER UPDATE AS BEGIN SET NOCOUNT ON; IF {string.Join(" OR ", columns.Select(c => $"UPDATE({Q(dialect, c)})"))} {Update(dialect, map, culture, $"{RowOf(dialect, map)}.{Q(dialect, parent.ForeignKey)} IN (SELECT i.{Q(dialect, parent.Key)} FROM inserted i)")}; END",
                ],
                SqlDialect.MySql =>
                [
                    $"CREATE TRIGGER {Q(dialect, name)} AFTER UPDATE ON {Q(dialect, parent.Table)} FOR EACH ROW BEGIN IF {string.Join(" OR ", columns.Select(c => $"NOT (OLD.{Q(dialect, c)} <=> NEW.{Q(dialect, c)})"))} THEN {For($"NEW.{Q(dialect, parent.Key)}")}; END IF; END",
                ],
                _ => [OracleCompound(dialect, name, $"UPDATE OF {string.Join(", ", columns.Select(c => Q(dialect, c)))}", parent.Table, parent.Key, "dn_k.EXTEND; dn_k(dn_k.LAST) := :NEW." + Q(dialect, parent.Key) + ";", For("dn_k(i)"))],
            });
        }

        foreach (var child in Children(map))
        {
            var name = TriggerName(map, child.Table, "c");
            var fk = Q(dialect, child.ForeignKey);
            string For(string key) => Update(dialect, map, culture, $"{RowOf(dialect, map)}.{Q(dialect, map.Key)} = {key}");
            statements.AddRange(dialect switch
            {
                SqlDialect.PostgreSql => Postgres(dialect, name, child.Table, $"AFTER INSERT OR DELETE OR UPDATE OF {fk}",
                    $"IF TG_OP <> 'DELETE' THEN {For($"NEW.{fk}")}; END IF; IF TG_OP <> 'INSERT' THEN {For($"OLD.{fk}")}; END IF;"),
                SqlDialect.Sqlite =>
                [
                    $"CREATE TRIGGER {Q(dialect, name + "i")} AFTER INSERT ON {Q(dialect, child.Table)} BEGIN {For($"NEW.{fk}")}; END",
                    $"CREATE TRIGGER {Q(dialect, name + "d")} AFTER DELETE ON {Q(dialect, child.Table)} BEGIN {For($"OLD.{fk}")}; END",
                    $"CREATE TRIGGER {Q(dialect, name + "u")} AFTER UPDATE OF {fk} ON {Q(dialect, child.Table)} BEGIN {For($"NEW.{fk}")}; {For($"OLD.{fk}")}; END",
                ],
                SqlDialect.SqlServer =>
                [
                    $"CREATE OR ALTER TRIGGER {Q(dialect, name)} ON {Q(dialect, child.Table)} AFTER INSERT, DELETE AS BEGIN SET NOCOUNT ON; {ForKeysIn(dialect, map, culture, $"SELECT i.{fk} FROM inserted i UNION SELECT d.{fk} FROM deleted d")}; END",
                    $"CREATE OR ALTER TRIGGER {Q(dialect, name + "u")} ON {Q(dialect, child.Table)} AFTER UPDATE AS BEGIN SET NOCOUNT ON; IF UPDATE({fk}) {ForKeysIn(dialect, map, culture, $"SELECT i.{fk} FROM inserted i UNION SELECT d.{fk} FROM deleted d")}; END",
                ],
                SqlDialect.MySql =>
                [
                    $"CREATE TRIGGER {Q(dialect, name + "i")} AFTER INSERT ON {Q(dialect, child.Table)} FOR EACH ROW {For($"NEW.{fk}")}",
                    $"CREATE TRIGGER {Q(dialect, name + "d")} AFTER DELETE ON {Q(dialect, child.Table)} FOR EACH ROW {For($"OLD.{fk}")}",
                    $"CREATE TRIGGER {Q(dialect, name + "u")} AFTER UPDATE ON {Q(dialect, child.Table)} FOR EACH ROW BEGIN IF NOT (OLD.{fk} <=> NEW.{fk}) THEN {For($"NEW.{fk}")}; {For($"OLD.{fk}")}; END IF; END",
                ],
                _ => [OracleCompound(dialect, name, $"INSERT OR DELETE OR UPDATE OF {fk}", child.Table, child.ForeignKey,
                    $"IF INSERTING OR UPDATING THEN dn_k.EXTEND; dn_k(dn_k.LAST) := :NEW.{fk}; END IF; IF DELETING OR UPDATING THEN dn_k.EXTEND; dn_k(dn_k.LAST) := :OLD.{fk}; END IF;",
                    For("dn_k(i)"))],
            });
        }

        return statements;
    }

    /// <summary>The statements that drop the triggers <see cref="Triggers" /> creates, where they exist: run before them, so a changed map replaces them.</summary>
    public static IReadOnlyList<string> DropTriggers(SqlDialect dialect, SqlDisplayNameMap map)
    {
        var drops = new List<string>();
        void Drop(string table, string name)
        {
            switch (dialect)
            {
                case SqlDialect.PostgreSql:
                    drops.Add($"DROP TRIGGER IF EXISTS {Q(dialect, name)} ON {Q(dialect, table)}");
                    drops.Add($"DROP FUNCTION IF EXISTS {Q(dialect, name)}()");
                    break;
                default:
                    drops.Add($"DROP TRIGGER IF EXISTS {Q(dialect, name)}");
                    break;
            }
        }

        foreach (var parent in Parents(map))
            Drop(parent.Table, TriggerName(map, parent.Table, "p"));
        foreach (var child in Children(map))
        {
            var name = TriggerName(map, child.Table, "c");
            Drop(child.Table, name);
            if (dialect is SqlDialect.Sqlite or SqlDialect.MySql)
            {
                Drop(child.Table, name + "i");
                Drop(child.Table, name + "d");
            }

            if (dialect is SqlDialect.Sqlite or SqlDialect.MySql or SqlDialect.SqlServer)
                Drop(child.Table, name + "u");
        }

        return drops;
    }

    private static string ForKeysIn(SqlDialect dialect, SqlDisplayNameMap map, string culture, string keys)
        => Update(dialect, map, culture, $"{RowOf(dialect, map)}.{Q(dialect, map.Key)} IN ({keys})");

    /// <summary>A PostgreSQL row trigger: its function, named as the trigger, running <paramref name="body" />.</summary>
    private static string[] Postgres(SqlDialect dialect, string name, string table, string events, string body) =>
    [
        $"CREATE OR REPLACE FUNCTION {Q(dialect, name)}() RETURNS trigger LANGUAGE plpgsql AS $dn$ BEGIN {body} RETURN NULL; END $dn$",
        $"CREATE TRIGGER {Q(dialect, name)} {events} ON {Q(dialect, table)} FOR EACH ROW EXECUTE FUNCTION {Q(dialect, name)}()",
    ];

    /// <summary>An Oracle compound trigger: the keys <paramref name="collect" /> keeps per row, then <paramref name="update" /> for each after the statement.</summary>
    private static string OracleCompound(SqlDialect dialect, string name, string events, string table, string keyColumn, string collect, string update)
        => $"CREATE OR REPLACE TRIGGER {Q(dialect, name)} FOR {events} ON {Q(dialect, table)} COMPOUND TRIGGER "
           + $"TYPE dn_keys IS TABLE OF {Q(dialect, table)}.{Q(dialect, keyColumn)}%TYPE; dn_k dn_keys := dn_keys(); "
           + $"AFTER EACH ROW IS BEGIN {collect} END AFTER EACH ROW; "
           + $"AFTER STATEMENT IS BEGIN FOR i IN 1 .. dn_k.COUNT LOOP {update}; END LOOP; END AFTER STATEMENT; END;";

    /// <summary>The direct parents tokens read: each table with the foreign key the record points at it by, and the columns read.</summary>
    private static IEnumerable<(string Table, string Key, string ForeignKey, IReadOnlyList<string> Columns)> Parents(SqlDisplayNameMap map)
        => map.Tokens.Where(static t => t.IsParent)
            .GroupBy(static t => (t.Table!, t.Key!, t.ForeignKey!))
            .Select(static g => (g.Key.Item1, g.Key.Item2, g.Key.Item3, (IReadOnlyList<string>)g.Select(static t => t.Column).Distinct().ToList()));

    /// <summary>The direct child tables counted: each with the column its rows point at the record by.</summary>
    private static IEnumerable<(string Table, string ForeignKey)> Children(SqlDisplayNameMap map)
        => map.Tokens.Where(static t => t.Kind == SqlDisplayNameTokenKind.Count).Select(static t => (t.Table!, t.ForeignKey!)).Distinct();

    /// <summary>
    ///     A trigger's name: <c>dn_</c>, a hash of the entity's table, the source table and the role, short enough for every dialect's
    ///     identifiers (PostgreSQL's 63 bytes); stable, so the drop finds what the create made.
    /// </summary>
    private static string TriggerName(SqlDisplayNameMap map, string source, string role)
    {
        var hash = 2166136261u; // FNV-1a: the same in the generator (netstandard2.0) and at runtime
        foreach (var c in map.Table + "|" + source + "|" + role)
        {
            hash ^= c;
            hash *= 16777619u;
        }

        return "dn_" + role + "_" + hash.ToString("x8");
    }
}
