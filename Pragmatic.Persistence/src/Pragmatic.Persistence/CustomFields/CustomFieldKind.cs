namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     What a custom field holds, declared by its definition and never read from the value's key. Each kind has one JSON form in the
///     values column, checked on every write.
/// </summary>
public enum CustomFieldKind
{
    /// <summary>A JSON string.</summary>
    Text,

    /// <summary>A JSON object of culture to string: <c>{"en":"Blue","it":"Blu"}</c>.</summary>
    TranslatedText,

    /// <summary>A JSON number.</summary>
    Number,

    /// <summary>A JSON <c>true</c> or <c>false</c>.</summary>
    Boolean,

    /// <summary>A JSON string: the key of an active option, from the definition's own options or from the option set it names.</summary>
    Choice,

    /// <summary>A JSON string holding a calendar date, <c>yyyy-MM-dd</c>.</summary>
    Date,

    /// <summary>A JSON string holding an absolute <c>http</c> or <c>https</c> address.</summary>
    Link,
}
