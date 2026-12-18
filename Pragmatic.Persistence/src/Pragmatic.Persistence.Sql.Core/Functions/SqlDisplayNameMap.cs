using System.Collections.Generic;

namespace Pragmatic.Persistence.Sql.Functions;

/// <summary>
///     What <see cref="SqlDisplayName" /> writes a <c>[HasDisplayName]</c> entity's statements from: its table and columns, the tokens its
///     patterns may name, and the boundary's pattern table (<c>TenantId</c>, <c>EntityType</c>, <c>Category</c>, <c>Language</c>,
///     <c>Parts</c>). The generator builds one per entity.
/// </summary>
/// <remarks>Linked into Pragmatic.SourceGenerator as source, internal there, as <see cref="SqlDisplayName" /> is.</remarks>
#if PRAGMATIC_SOURCE_GENERATOR
internal
#else
public
#endif
    sealed class SqlDisplayNameMap
{
    /// <param name="entityType">The value of the pattern table's <c>EntityType</c> for this entity.</param>
    /// <param name="table">The entity's table.</param>
    /// <param name="key">The entity's key column.</param>
    /// <param name="name">The column the name is written to (a <c>LocalizedString</c>'s JSON).</param>
    /// <param name="patternTable">The boundary's pattern table.</param>
    /// <param name="tokens">The tokens a pattern may name.</param>
    /// <param name="tenant">The entity's tenant column; null when the entity belongs to no tenant.</param>
    /// <param name="patternsByTenant">True when the pattern table has a <c>TenantId</c> column.</param>
    /// <param name="category">The classifying column (<c>[ClassifiedBy]</c>); null without one.</param>
    /// <param name="customFields">The custom fields column; null without <c>[HasCustomFields]</c>.</param>
    /// <param name="defaultParts">The attribute's pattern as parts JSON (<c>DisplayNamePatterns.ToJson</c>); null for the key.</param>
    /// <param name="patternColumn">
    ///     The pattern table's column for one of the five names above, under the solution's naming convention; null for the names as written.
    /// </param>
    public SqlDisplayNameMap(string entityType, string table, string key, string name, string patternTable, IReadOnlyList<SqlDisplayNameToken> tokens,
        string? tenant = null, bool patternsByTenant = false, string? category = null, string? customFields = null, string? defaultParts = null,
        System.Func<string, string>? patternColumn = null)
    {
        _patternColumn = patternColumn;
        EntityType = entityType;
        Table = table;
        Key = key;
        Name = name;
        PatternTable = patternTable;
        Tokens = tokens;
        Tenant = tenant;
        PatternsByTenant = patternsByTenant;
        Category = category;
        CustomFields = customFields;
        DefaultParts = defaultParts;
    }

    /// <summary>The value of the pattern table's <c>EntityType</c> for this entity.</summary>
    public string EntityType { get; }

    /// <summary>The entity's table.</summary>
    public string Table { get; }

    /// <summary>The entity's key column.</summary>
    public string Key { get; }

    /// <summary>The column the name is written to.</summary>
    public string Name { get; }

    /// <summary>The boundary's pattern table.</summary>
    public string PatternTable { get; }

    /// <summary>The tokens a pattern may name.</summary>
    public IReadOnlyList<SqlDisplayNameToken> Tokens { get; }

    /// <summary>The entity's tenant column; null when the entity belongs to no tenant.</summary>
    public string? Tenant { get; }

    /// <summary>True when the pattern table has a <c>TenantId</c> column.</summary>
    public bool PatternsByTenant { get; }

    /// <summary>The classifying column; null without one.</summary>
    public string? Category { get; }

    /// <summary>The custom fields column; null without one.</summary>
    public string? CustomFields { get; }

    /// <summary>The attribute's pattern as parts JSON; null for the key.</summary>
    public string? DefaultParts { get; }

    private readonly System.Func<string, string>? _patternColumn;

    /// <summary>The pattern table's column called <paramref name="name" /> (<c>TenantId</c>, <c>EntityType</c>, <c>Category</c>, <c>Language</c> or <c>Parts</c>).</summary>
    public string PatternColumn(string name) => _patternColumn is null ? name : _patternColumn(name);
}
