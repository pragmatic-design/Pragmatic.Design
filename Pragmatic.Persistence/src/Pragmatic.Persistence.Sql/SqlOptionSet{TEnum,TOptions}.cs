using Pragmatic.Persistence.OptionSets;
using Pragmatic.Persistence.Sql.Conversion;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     An enum marked <see cref="OptionSetAttribute" /> stored as its key, as EF Core's branch stores it: the generator
///     binds the column through this converter, <typeparamref name="TOptions" /> being the <c>{Enum}Options</c> class it
///     wrote for the enum.
/// </summary>
public sealed class SqlOptionSet<TEnum, TOptions> : ISqlConverter<TEnum, string>
    where TEnum : struct, Enum
    where TOptions : IOptionSet<TEnum>
{
    public static string ToStore(TEnum value) => TOptions.ToKey(value);

    /// <summary>
    ///     Throws for a key the set does not declare: the row was written by something else, and reading it as the enum's
    ///     default would hide that.
    /// </summary>
    public static TEnum FromStore(string value)
        => TOptions.TryFromKey(value, out var result)
            ? result
            : throw new InvalidOperationException($"The stored value '{value}' is not a key of {typeof(TEnum).Name}.");
}
