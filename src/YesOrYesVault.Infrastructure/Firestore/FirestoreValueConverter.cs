using System.Collections;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace YesOrYesVault.Infrastructure.Firestore;

/// <summary>
/// Traduce entre valores de .NET y el JSON "tipado" de la API REST de Firestore:
/// <c>"hola"</c> ⇄ <c>{"stringValue": "hola"}</c>, <c>5</c> ⇄ <c>{"integerValue": "5"}</c>, etc.
///
/// Tipos soportados al escribir: null, bool, int/long, double/float/decimal, string,
/// DateTimeOffset/DateTime, byte[], cualquier IDictionary con llaves string (map)
/// y cualquier IEnumerable (array).
///
/// Al leer devuelve: null, bool, long, double, string, DateTimeOffset, byte[],
/// List&lt;object?&gt; y Dictionary&lt;string, object?&gt;.
/// </summary>
public static class FirestoreValueConverter
{
    // ─── .NET → Firestore ────────────────────────────────────────────────────

    public static JsonObject ToFields(IEnumerable<KeyValuePair<string, object?>> fields)
    {
        var obj = new JsonObject();
        foreach (var (key, value) in fields) obj[key] = ToValue(value);
        return obj;
    }

    public static JsonObject ToValue(object? value) => value switch
    {
        null => new JsonObject { ["nullValue"] = null },
        bool b => new JsonObject { ["booleanValue"] = b },
        int or long or short or byte or uint
            => new JsonObject { ["integerValue"] = Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) },
        double or float or decimal
            => new JsonObject { ["doubleValue"] = Convert.ToDouble(value, CultureInfo.InvariantCulture) },
        string s => new JsonObject { ["stringValue"] = s },
        DateTimeOffset dto => new JsonObject { ["timestampValue"] = Rfc3339(dto) },
        DateTime dt => new JsonObject { ["timestampValue"] = Rfc3339(new DateTimeOffset(dt.ToUniversalTime())) },
        byte[] bytes => new JsonObject { ["bytesValue"] = Convert.ToBase64String(bytes) },
        IDictionary map => new JsonObject { ["mapValue"] = new JsonObject { ["fields"] = MapFields(map) } },
        IEnumerable list => new JsonObject { ["arrayValue"] = new JsonObject { ["values"] = ArrayValues(list) } },
        _ => throw new NotSupportedException($"Tipo no soportado por Firestore: {value.GetType().Name}")
    };

    private static JsonObject MapFields(IDictionary map)
    {
        var fields = new JsonObject();
        foreach (DictionaryEntry entry in map)
        {
            string key = entry.Key as string
                ?? throw new NotSupportedException("Las llaves de un map de Firestore deben ser string.");
            fields[key] = ToValue(entry.Value);
        }
        return fields;
    }

    private static JsonArray ArrayValues(IEnumerable list)
    {
        var values = new JsonArray();
        foreach (object? item in list) values.Add(ToValue(item));
        return values;
    }

    private static string Rfc3339(DateTimeOffset dto) =>
        dto.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    // ─── Firestore → .NET ────────────────────────────────────────────────────

    public static Dictionary<string, object?> FromFields(JsonElement fields)
    {
        var result = new Dictionary<string, object?>();
        if (fields.ValueKind != JsonValueKind.Object) return result;

        foreach (var property in fields.EnumerateObject())
            result[property.Name] = FromValue(property.Value);
        return result;
    }

    public static object? FromValue(JsonElement value)
    {
        foreach (var property in value.EnumerateObject())
        {
            var v = property.Value;
            switch (property.Name)
            {
                case "nullValue": return null;
                case "booleanValue": return v.GetBoolean();
                case "integerValue": return long.Parse(v.GetString()!, CultureInfo.InvariantCulture);
                case "doubleValue": return v.GetDouble();
                case "stringValue": return v.GetString();
                case "referenceValue": return v.GetString();
                case "timestampValue":
                    return DateTimeOffset.Parse(v.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
                case "bytesValue": return Convert.FromBase64String(v.GetString()!);
                case "arrayValue":
                    var list = new List<object?>();
                    if (v.TryGetProperty("values", out var items))
                        foreach (var item in items.EnumerateArray()) list.Add(FromValue(item));
                    return list;
                case "mapValue":
                    return v.TryGetProperty("fields", out var mapFields)
                        ? FromFields(mapFields)
                        : new Dictionary<string, object?>();
                case "geoPointValue":
                    return v.Clone(); // no lo usamos; se devuelve crudo
            }
        }
        return null;
    }
}
