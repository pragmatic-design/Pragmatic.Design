using System.Globalization;
using System.Text.Json;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>The JSON form each <see cref="CustomFieldKind" /> accepts.</summary>
public static class CustomFieldKinds
{
    /// <summary>Whether <paramref name="value" /> is a value of <paramref name="kind" />. A choice's option is checked apart.</summary>
    public static bool Accepts(CustomFieldKind kind, JsonElement value) => kind switch
    {
        CustomFieldKind.Text or CustomFieldKind.Choice => value.ValueKind == JsonValueKind.String,
        CustomFieldKind.TranslatedText => IsTranslation(value),
        CustomFieldKind.Number => value.ValueKind == JsonValueKind.Number,
        CustomFieldKind.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        CustomFieldKind.Date => value.ValueKind == JsonValueKind.String
            && DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        CustomFieldKind.Link => value.ValueKind == JsonValueKind.String
            && Uri.TryCreate(value.GetString(), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
        _ => false,
    };

    private static bool IsTranslation(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
            return false;
        var any = false;
        foreach (var culture in value.EnumerateObject())
        {
            if (culture.Value.ValueKind != JsonValueKind.String)
                return false;
            any = true;
        }

        return any;
    }
}
