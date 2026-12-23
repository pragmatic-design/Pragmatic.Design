namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Transforms;

/// <summary>The kinds of value a document field holds, each written and read one way.</summary>
internal enum DocKind
{
    String,
    Int32,
    Int64,

    /// <summary>A <c>ulong</c>, stored as an Int64 (BSON and JSON have no unsigned 64-bit number): a Pragmatic entity's RowVersion.</summary>
    UInt64,
    Double,
    Decimal,
    Boolean,
    Guid,
    DateTimeOffset,
    DateTime,
    Enum,
    Embedded,
    List,

    /// <summary>A <c>Pragmatic.Cryptography.ProtectedValue</c>: its packed bytes as Base64 text, as the audit trail's hashes are stored.</summary>
    Protected,

    /// <summary>A <c>Pragmatic.Internationalization.Types.LocalizedString</c>: the JSON text of culture → text EF Core's converter writes.</summary>
    Localized,

    /// <summary>A <c>DateOnly</c>, as its <c>yyyy-MM-dd</c> text: the Sql engine's text form, which sorts as the day does.</summary>
    DateOnly,

    /// <summary>A <c>TimeOnly</c>, as its <c>HH:mm:ss.fffffff</c> text: the Sql engine's text form, which sorts as the time does.</summary>
    TimeOnly,

    /// <summary>A <c>TimeSpan</c>, as its 64-bit ticks, as the Sql engine stores it.</summary>
    TimeSpan,

    /// <summary>An <c>[OptionSet]</c> enum, as its key (text), as EF Core's branch and the Sql engine store it: never its number.</summary>
    OptionSet,

    /// <summary>
    ///     A row's <c>CustomFieldValues</c> (#1149): a subdocument of native values on MongoDB, the JSON object on Cosmos DB, read back through
    ///     the type's own <c>Parse</c>.
    /// </summary>
    JsonObject,

    /// <summary>A custom field definition's <c>CustomFieldOptions</c>: an array of option documents, the JSON array on Cosmos DB.</summary>
    JsonArray,
}
