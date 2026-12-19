using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Pragmatic.Result;
using Pragmatic.Result.Http;

namespace Pragmatic.Persistence.UserData;

/// <summary>
///     The kinds of user profile data an application knows, each with the type its payload must read as: <c>grid-layout</c>, and every type
///     with <see cref="UserDataAttribute" />, which the generator registers when its assembly loads.
/// </summary>
public static class UserDataKinds
{
    private static readonly Lock Gate = new();

    private static readonly Dictionary<string, Kind> Known = new(StringComparer.Ordinal)
    {
        [GridLayout.Kind] = new Kind(typeof(GridLayout), (payload, _) => Rewrite(payload, UserDataJsonContext.Default.GridLayout)),
    };

    /// <summary>
    ///     Registers <typeparamref name="T" /> as the payload of <paramref name="kind" />. Called by the code the generator writes for a type with
    ///     <see cref="UserDataAttribute" />; the payload is read and written with the application's JSON options.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="kind" /> is already another type's.</exception>
    public static void Register<T>(string kind)
    {
        Ensure.Ensure.ThrowIfNullOrWhiteSpace(kind);
        lock (Gate)
        {
            if (Known.TryGetValue(kind, out var known))
            {
                if (known.Payload == typeof(T))
                    return;
                throw new InvalidOperationException($"The user data kind '{kind}' is already {known.Payload.FullName}'s, so {typeof(T).FullName} cannot be it too.");
            }

            Known[kind] = new Kind(typeof(T), static (payload, options) => Rewrite(payload, (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T))));
        }
    }

    /// <summary>Whether <paramref name="kind" /> is registered.</summary>
    public static bool IsKnown(string kind)
    {
        lock (Gate)
            return Known.ContainsKey(kind);
    }

    /// <summary>
    ///     <paramref name="payload" /> read as <paramref name="kind" />'s type and written back as it writes itself; a bad request when the kind is
    ///     not registered, or the payload does not read as its type.
    /// </summary>
    internal static Result<string, IError> Normalize(string kind, JsonElement payload, JsonSerializerOptions options)
    {
        Kind? known;
        lock (Gate)
            Known.TryGetValue(kind, out known);
        if (known is null)
            return Refused("kind", $"'{kind}' is not a kind of user data this application knows.");

        try
        {
            return known.Rewrite(payload, options) is { } json
                ? Result<string, IError>.Success(json)
                : Refused("payload", $"A '{kind}' document needs a payload.");
        }
        catch (JsonException e)
        {
            // The payload came from the caller: a shape its kind's type does not read is their request's fault, answered as one.
            return Refused("payload", $"The payload is not a '{kind}': {e.Message}");
        }
    }

    private static Result<string, IError> Refused(string field, string reason)
        => Result<string, IError>.Failure(new BadRequestError { Field = field, Reason = reason });

    /// <summary>The payload as <paramref name="info" /> reads it, written back; null when it reads as nothing.</summary>
    private static string? Rewrite<T>(JsonElement payload, JsonTypeInfo<T> info)
        => payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null || payload.Deserialize(info) is not { } value
            ? null
            : JsonSerializer.Serialize(value, info);

    private sealed record Kind(Type Payload, Func<JsonElement, JsonSerializerOptions, string?> Rewrite);
}
