using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using YesOrYesVault.Infrastructure.Firebase;

namespace YesOrYesVault.Infrastructure.Firestore;

/// <summary>
/// Cliente REST de Cloud Firestore. Cada petición va con el ID token del usuario,
/// así que las reglas de seguridad de Firestore se aplican siempre.
///
/// Las rutas son relativas a la raíz de la base, por ejemplo:
/// <c>empresas/acme.com/usuarios/{uid}</c>.
/// </summary>
public sealed class FirestoreClient
{
    private readonly HttpClient _http;
    private readonly IFirebaseTokenProvider _tokens;
    private readonly string _databaseName;   // projects/{id}/databases/(default)
    private readonly string _documentsUrl;   // https://firestore.googleapis.com/v1/projects/{id}/databases/(default)/documents

    public FirestoreClient(HttpClient http, IFirebaseTokenProvider tokens, FirebaseOptions options)
    {
        _http = http;
        _tokens = tokens;
        _databaseName = $"projects/{options.ProjectId}/databases/(default)";
        _documentsUrl = $"https://firestore.googleapis.com/v1/{_databaseName}/documents";
    }

    // ─── Lectura ─────────────────────────────────────────────────────────────

    /// <summary>Lee un documento. Devuelve null si no existe.</summary>
    public async Task<FirestoreDocument?> GetAsync(string documentPath, CancellationToken ct = default)
    {
        using var request = await NewRequestAsync(HttpMethod.Get, $"{_documentsUrl}/{Escape(documentPath)}", ct);
        using var response = await _http.SendAsync(request, ct);

        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        await EnsureSuccessAsync(response, ct);

        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return ParseDocument(json.RootElement);
    }

    /// <summary>Lista todos los documentos de una colección (paginando automáticamente).</summary>
    public async Task<IReadOnlyList<FirestoreDocument>> ListAsync(string collectionPath, CancellationToken ct = default)
    {
        var documents = new List<FirestoreDocument>();
        string? pageToken = null;

        do
        {
            string url = $"{_documentsUrl}/{Escape(collectionPath)}?pageSize=300";
            if (pageToken is not null) url += $"&pageToken={Uri.EscapeDataString(pageToken)}";

            using var request = await NewRequestAsync(HttpMethod.Get, url, ct);
            using var response = await _http.SendAsync(request, ct);
            await EnsureSuccessAsync(response, ct);

            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var root = json.RootElement;

            if (root.TryGetProperty("documents", out var docs))
                foreach (var doc in docs.EnumerateArray()) documents.Add(ParseDocument(doc));

            pageToken = root.TryGetProperty("nextPageToken", out var next) ? next.GetString() : null;
        }
        while (!string.IsNullOrEmpty(pageToken));

        return documents;
    }

    /// <summary>
    /// Documentos de una colección cuyo campo arreglo contiene <paramref name="value"/>
    /// (equivale a <c>whereArrayContains</c>). Ejemplo: bóvedas donde el usuario es miembro.
    /// </summary>
    public Task<IReadOnlyList<FirestoreDocument>> QueryArrayContainsAsync(
        string parentDocumentPath, string collectionId, string fieldPath, object value, CancellationToken ct = default) =>
        QueryAsync(parentDocumentPath, collectionId, fieldPath, "ARRAY_CONTAINS", value, ct);

    /// <summary>
    /// Documentos de una colección cuyo campo es igual a <paramref name="value"/> (equivale a <c>whereEqualTo</c>).
    /// <paramref name="parentDocumentPath"/> vacío = colección en la raíz de la base.
    /// </summary>
    public Task<IReadOnlyList<FirestoreDocument>> QueryEqualAsync(
        string parentDocumentPath, string collectionId, string fieldPath, object value, CancellationToken ct = default) =>
        QueryAsync(parentDocumentPath, collectionId, fieldPath, "EQUAL", value, ct);

    private async Task<IReadOnlyList<FirestoreDocument>> QueryAsync(
        string parentDocumentPath, string collectionId, string fieldPath, string op, object value, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["structuredQuery"] = new JsonObject
            {
                ["from"] = new JsonArray(new JsonObject { ["collectionId"] = collectionId }),
                ["where"] = new JsonObject
                {
                    ["fieldFilter"] = new JsonObject
                    {
                        ["field"] = new JsonObject { ["fieldPath"] = fieldPath },
                        ["op"] = op,
                        ["value"] = FirestoreValueConverter.ToValue(value)
                    }
                }
            }
        };

        string parent = string.IsNullOrEmpty(parentDocumentPath)
            ? _documentsUrl
            : $"{_documentsUrl}/{Escape(parentDocumentPath)}";

        using var request = await NewRequestAsync(HttpMethod.Post, $"{parent}:runQuery", ct);
        request.Content = JsonContent.Create(body);

        using var response = await _http.SendAsync(request, ct);
        await EnsureSuccessAsync(response, ct);

        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var documents = new List<FirestoreDocument>();
        foreach (var item in json.RootElement.EnumerateArray())
        {
            // Las filas sin "document" solo traen readTime (resultado vacío)
            if (item.TryGetProperty("document", out var doc)) documents.Add(ParseDocument(doc));
        }
        return documents;
    }

    // ─── Escritura ───────────────────────────────────────────────────────────

    /// <summary>Crea el documento; falla si ya existe.</summary>
    public Task CreateAsync(string documentPath, IReadOnlyDictionary<string, object?> fields, CancellationToken ct = default) =>
        CommitAsync([new FirestoreWrite.Set(documentPath, fields) { MustExist = false }], ct);

    /// <summary>Crea o reemplaza el documento completo (como <c>.set()</c>).</summary>
    public Task SetAsync(string documentPath, IReadOnlyDictionary<string, object?> fields, CancellationToken ct = default) =>
        CommitAsync([new FirestoreWrite.Set(documentPath, fields)], ct);

    /// <summary>Actualiza solo los campos indicados; el documento debe existir (como <c>.update()</c>).</summary>
    public Task UpdateAsync(string documentPath, IReadOnlyDictionary<string, object?> fields, CancellationToken ct = default) =>
        CommitAsync([new FirestoreWrite.Set(documentPath, fields)
        {
            UpdateMask = fields.Keys.Select(k => FieldPath.Of(k)).ToList(),
            MustExist = true
        }], ct);

    public Task DeleteAsync(string documentPath, CancellationToken ct = default) =>
        CommitAsync([new FirestoreWrite.Delete(documentPath)], ct);

    /// <summary>
    /// Aplica varias escrituras de forma atómica: o se aplican todas o ninguna
    /// (equivale a <c>firestore.batch()</c> + <c>commit()</c> en Android).
    /// </summary>
    public async Task CommitAsync(IEnumerable<FirestoreWrite> writes, CancellationToken ct = default)
    {
        var body = new JsonObject { ["writes"] = new JsonArray(writes.Select(ToJson).ToArray<JsonNode?>()) };

        using var request = await NewRequestAsync(HttpMethod.Post, $"{_documentsUrl}:commit", ct);
        request.Content = JsonContent.Create(body);

        using var response = await _http.SendAsync(request, ct);
        await EnsureSuccessAsync(response, ct);
    }

    /// <summary>
    /// Aplica muchas escrituras en lotes de hasta 500 (el límite de un commit).
    /// Cada lote es atómico, pero el conjunto NO: si un lote falla, los anteriores ya se aplicaron.
    /// Sirve para borrados grandes que se pueden reintentar.
    /// </summary>
    public async Task CommitInChunksAsync(IReadOnlyList<FirestoreWrite> writes, CancellationToken ct = default)
    {
        const int maxWritesPerCommit = 500;
        for (int i = 0; i < writes.Count; i += maxWritesPerCommit)
            await CommitAsync(writes.Skip(i).Take(maxWritesPerCommit), ct);
    }

    private JsonObject ToJson(FirestoreWrite write)
    {
        switch (write)
        {
            case FirestoreWrite.Delete delete:
                return new JsonObject { ["delete"] = FullName(delete.DocumentPath) };

            case FirestoreWrite.Set set:
                var json = new JsonObject
                {
                    ["update"] = new JsonObject
                    {
                        ["name"] = FullName(set.DocumentPath),
                        ["fields"] = FirestoreValueConverter.ToFields(set.Fields)
                    }
                };

                if (set.UpdateMask is not null)
                    json["updateMask"] = new JsonObject
                    {
                        ["fieldPaths"] = new JsonArray(set.UpdateMask.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray())
                    };

                var transforms = new JsonArray();
                foreach (var union in set.ArrayUnions ?? [])
                    transforms.Add(Transform(union.FieldPath, "appendMissingElements", union.Elements));
                foreach (var remove in set.ArrayRemoves ?? [])
                    transforms.Add(Transform(remove.FieldPath, "removeAllFromArray", remove.Elements));
                if (transforms.Count > 0) json["updateTransforms"] = transforms;

                if (set.MustExist is bool mustExist)
                    json["currentDocument"] = new JsonObject { ["exists"] = mustExist };

                return json;

            default:
                throw new NotSupportedException(write.GetType().Name);
        }
    }

    private static JsonObject Transform(string fieldPath, string kind, IReadOnlyList<object?> elements) => new()
    {
        ["fieldPath"] = fieldPath,
        [kind] = new JsonObject
        {
            ["values"] = new JsonArray(elements.Select(e => (JsonNode?)FirestoreValueConverter.ToValue(e)).ToArray())
        }
    };

    // ─── Utilidades ──────────────────────────────────────────────────────────

    private async Task<HttpRequestMessage> NewRequestAsync(HttpMethod method, string url, CancellationToken ct)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await _tokens.GetIdTokenAsync(ct));
        return request;
    }

    private FirestoreDocument ParseDocument(JsonElement doc)
    {
        string name = doc.GetProperty("name").GetString()!;
        string prefix = _databaseName + "/documents/";
        string path = name.StartsWith(prefix, StringComparison.Ordinal) ? name[prefix.Length..] : name;

        var fields = doc.TryGetProperty("fields", out var f)
            ? FirestoreValueConverter.FromFields(f)
            : new Dictionary<string, object?>();

        return new FirestoreDocument(path, fields);
    }

    private string FullName(string documentPath) => $"{_databaseName}/documents/{documentPath}";

    private static string Escape(string path) =>
        string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;

        string raw = await response.Content.ReadAsStringAsync(ct);
        string status = "UNKNOWN";
        string message = raw;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var error = doc.RootElement.GetProperty("error");
            status = error.TryGetProperty("status", out var s) ? s.GetString() ?? status : status;
            message = error.TryGetProperty("message", out var m) ? m.GetString() ?? message : message;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // respuesta no JSON: dejamos el texto crudo
        }

        throw new FirestoreException(response.StatusCode, status, status switch
        {
            "PERMISSION_DENIED" => "No tienes permiso para esta operación.",
            "UNAUTHENTICATED" => "Tu sesión expiró. Vuelve a iniciar sesión.",
            _ => message
        });
    }
}
