using Pragmatic.Persistence.Documents.Planning;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     The order keys a generated grid adapter of a <c>[HasCustomFields]</c> entity sorts a custom field by on the documents engine (#1149), as the
///     Sql engine's <c>SqlOrderKey.OnJsonKey</c>: the values' field, the field's id picked when the ordering is composed.
/// </summary>
public static class DocCustomFieldKeys
{
    /// <summary>
    ///     The key under <paramref name="field" />. One key serves every <paramref name="kind" />: MongoDB and Cosmos DB sort a field by the type
    ///     its values are stored as, then by value, so a number field sorts as numbers and a text field as text. On MongoDB a document without the
    ///     field sorts first, as a NULL does.
    /// </summary>
    public static DocOrderKey OrderKey(string field, JsonKeyKind kind) => DocOrderKey.Under(field);
}
