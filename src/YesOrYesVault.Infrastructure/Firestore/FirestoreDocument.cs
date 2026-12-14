namespace YesOrYesVault.Infrastructure.Firestore;

/// <summary>Documento leído de Firestore con sus campos ya convertidos a tipos de .NET.</summary>
public sealed class FirestoreDocument
{
    public FirestoreDocument(string path, IReadOnlyDictionary<string, object?> fields)
    {
        Path = path;
        Fields = fields;
    }

    /// <summary>Ruta relativa, por ejemplo <c>empresas/acme.com/usuarios/abc123</c>.</summary>
    public string Path { get; }

    public string Id => Path[(Path.LastIndexOf('/') + 1)..];

    public IReadOnlyDictionary<string, object?> Fields { get; }

    public string? GetString(string field) => Get(field) as string;

    public bool? GetBool(string field) => Get(field) as bool?;

    public long? GetLong(string field) => Get(field) as long?;

    public DateTimeOffset? GetTimestamp(string field) => Get(field) as DateTimeOffset?;

    public IReadOnlyList<object?> GetArray(string field) =>
        Get(field) as IReadOnlyList<object?> ?? [];

    public IReadOnlyList<string> GetStringList(string field) =>
        GetArray(field).OfType<string>().ToList();

    public IReadOnlyDictionary<string, object?> GetMap(string field) =>
        Get(field) as IReadOnlyDictionary<string, object?> ?? new Dictionary<string, object?>();

    private object? Get(string field) => Fields.TryGetValue(field, out var value) ? value : null;
}
