using Pragmatic.Persistence.Documents.Mongo.Bson;

namespace Pragmatic.Persistence.ReportQueries.Engines.Documents;

/// <summary>
///     The values of one <c>$group</c> result document, by name, in the types BSON holds them: the report plan converts each to its column's type
///     (<see cref="ReportPlan.Present" />), as it converts what EF Core and the Sql engine answer.
/// </summary>
internal static class DocReportValues
{
    public static Dictionary<string, object?> Of(BsonDocument document)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        var reader = document.Reader();
        while (reader.ReadElement(out var type, out var name))
        {
            var key = System.Text.Encoding.UTF8.GetString(name);
            switch (type)
            {
                case BsonType.String: values[key] = reader.ReadString(); break;
                case BsonType.Int32: values[key] = (long)reader.ReadInt32(); break;
                case BsonType.Int64: values[key] = reader.ReadInt64(); break;
                case BsonType.Double: values[key] = reader.ReadDouble(); break;
                case BsonType.Decimal128: values[key] = reader.ReadDecimal(); break;
                case BsonType.Boolean: values[key] = reader.ReadBoolean(); break;
                case BsonType.DateTime: values[key] = reader.ReadDateTime(); break;
                case BsonType.Binary: values[key] = reader.ReadGuid(); break;
                case BsonType.Null: values[key] = null; break;
                default: values[key] = null; reader.Skip(); break;
            }
        }

        return values;
    }
}
