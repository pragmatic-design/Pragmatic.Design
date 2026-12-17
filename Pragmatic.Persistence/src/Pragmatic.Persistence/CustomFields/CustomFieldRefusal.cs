namespace Pragmatic.Persistence.CustomFields;

/// <summary>Why a save refused a custom field value (<see cref="CustomFieldError" />).</summary>
public enum CustomFieldRefusal
{
    /// <summary>The row holds a key no definition of its tenant and entity type declares.</summary>
    UnknownField,

    /// <summary>The value is not of the definition's kind.</summary>
    WrongKind,

    /// <summary>A required field holds no value.</summary>
    Required,

    /// <summary>A choice names a key its options do not hold.</summary>
    UnknownOption,

    /// <summary>A choice names an option that may no longer be chosen.</summary>
    InactiveOption,

    /// <summary>The caller lacks the definition's write permission and the save changes the value.</summary>
    NotWritable,
}
