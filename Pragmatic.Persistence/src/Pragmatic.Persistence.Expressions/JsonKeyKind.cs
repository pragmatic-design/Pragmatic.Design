namespace Pragmatic.Persistence.Expressions;

/// <summary>How a key of a JSON column known only at runtime is read: the read of <see cref="JsonKeyReads" /> of the same name.</summary>
public enum JsonKeyKind
{
    /// <summary><see cref="JsonKeyReads.Text" />.</summary>
    Text,

    /// <summary><see cref="JsonKeyReads.Number" />.</summary>
    Number,

    /// <summary><see cref="JsonKeyReads.Boolean" />.</summary>
    Boolean,
}
