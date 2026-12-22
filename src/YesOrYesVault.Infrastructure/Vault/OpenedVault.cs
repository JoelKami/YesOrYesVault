using System.Security.Cryptography;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Infrastructure.Firestore;

namespace YesOrYesVault.Infrastructure.Vault;

/// <summary>
/// Bóveda abierta (personal o compartida): contiene su clave AES en memoria.
/// Todo se cifra/descifra localmente; Firestore solo recibe blobs.
/// Dispose = borrar la clave de la memoria.
///
/// Estructura en Firestore (igual para ambos tipos):
///   {bóveda}/categorias/{catId}     datos{cipherText, iv}, fecha_creacion
///   {bóveda}/credenciales/{credId}  categoria_id, datos{cipherText, iv}, fecha_actualizacion
/// </summary>
public sealed class OpenedVault : IDisposable
{
    private readonly FirestoreClient _db;
    private readonly SymmetricKey _key;
    private readonly string _basePath;
    private readonly string _scope;

    internal OpenedVault(
        FirestoreClient db, SymmetricKey key, string basePath, string scope, string id, string name, bool isShared)
    {
        _db = db;
        _key = key;
        _basePath = basePath;
        _scope = scope;
        Id = id;
        Name = name;
        IsShared = isShared;
    }

    /// <summary>Id de la bóveda ("personal" para la bóveda personal).</summary>
    public string Id { get; }

    /// <summary>Nombre ya descifrado.</summary>
    public string Name { get; }

    public bool IsShared { get; }

    /// <summary>Cuántos ítems no se pudieron descifrar en la última lectura (alterados o dañados).</summary>
    public int LastUnreadableCount { get; private set; }

    private string CategoriesPath => $"{_basePath}/categorias";
    private string CredentialsPath => $"{_basePath}/credenciales";

    // ─── Categorías ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<VaultCategory>> GetCategoriesAsync(CancellationToken ct = default)
    {
        var docs = await _db.ListAsync(CategoriesPath, ct);
        var categories = new List<VaultCategory>();

        foreach (var doc in docs)
        {
            if (TryDecrypt<CategoryData>(doc, VaultAad.Category(_scope, doc.Id), out var data))
                categories.Add(new VaultCategory(doc.Id, data.Name));
        }

        return categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<VaultCategory> CreateCategoryAsync(string name, CancellationToken ct = default)
    {
        string id = NewId();
        var payload = VaultItemCipher.Encrypt(new CategoryData(name.Trim()), _key, VaultAad.Category(_scope, id));

        await _db.CreateAsync($"{CategoriesPath}/{id}", new Dictionary<string, object?>
        {
            ["datos"] = EncryptedPayloadMapper.ToMap(payload),
            ["fecha_creacion"] = DateTimeOffset.UtcNow
        }, ct);

        return new VaultCategory(id, name.Trim());
    }

    public async Task<VaultCategory> RenameCategoryAsync(string categoryId, string newName, CancellationToken ct = default)
    {
        var payload = VaultItemCipher.Encrypt(new CategoryData(newName.Trim()), _key, VaultAad.Category(_scope, categoryId));

        await _db.UpdateAsync($"{CategoriesPath}/{categoryId}", new Dictionary<string, object?>
        {
            ["datos"] = EncryptedPayloadMapper.ToMap(payload)
        }, ct);

        return new VaultCategory(categoryId, newName.Trim());
    }

    /// <summary>
    /// Elimina la categoría. Sus credenciales NO se borran: pasan a "sin categoría",
    /// todo en un solo commit atómico.
    /// </summary>
    public Task DeleteCategoryAsync(string categoryId, IEnumerable<string> credentialIdsInCategory, CancellationToken ct = default)
    {
        var writes = new List<FirestoreWrite>();

        foreach (string credentialId in credentialIdsInCategory)
        {
            writes.Add(new FirestoreWrite.Set(
                $"{CredentialsPath}/{credentialId}",
                new Dictionary<string, object?> { ["categoria_id"] = null })
            {
                UpdateMask = ["categoria_id"],
                MustExist = true
            });
        }

        writes.Add(new FirestoreWrite.Delete($"{CategoriesPath}/{categoryId}"));
        return _db.CommitAsync(writes, ct);
    }

    // ─── Credenciales ────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<VaultCredential>> GetCredentialsAsync(CancellationToken ct = default)
    {
        var docs = await _db.ListAsync(CredentialsPath, ct);
        var credentials = new List<VaultCredential>();
        LastUnreadableCount = 0;

        foreach (var doc in docs)
        {
            if (TryDecrypt<CredentialData>(doc, VaultAad.Credential(_scope, doc.Id), out var data))
            {
                credentials.Add(new VaultCredential(
                    doc.Id,
                    doc.GetString("categoria_id"),
                    data,
                    doc.GetTimestamp("fecha_actualizacion") ?? DateTimeOffset.MinValue));
            }
            else
            {
                LastUnreadableCount++;
            }
        }

        return credentials;
    }

    /// <summary>
    /// Crea (id null) o reemplaza una credencial. Con <paramref name="previous"/> (la versión guardada),
    /// si algo cambió, esa versión pasa al historial (ver <see cref="CredentialHistory"/>); todo va
    /// en el mismo blob cifrado.
    /// </summary>
    public async Task<VaultCredential> SaveCredentialAsync(
        string? id, string? categoryId, CredentialData data, VaultCredential? previous = null, CancellationToken ct = default)
    {
        id ??= NewId();
        var now = DateTimeOffset.UtcNow;
        data = CredentialHistory.Apply(previous, data, categoryId);
        var payload = VaultItemCipher.Encrypt(data, _key, VaultAad.Credential(_scope, id));

        await _db.SetAsync($"{CredentialsPath}/{id}", new Dictionary<string, object?>
        {
            ["categoria_id"] = categoryId,
            ["datos"] = EncryptedPayloadMapper.ToMap(payload),
            ["fecha_actualizacion"] = now
        }, ct);

        return new VaultCredential(id, categoryId, data, now);
    }

    /// <summary>
    /// Crea una credencial nueva desde un respaldo, tal cual: con su historial y sin pasar por
    /// <see cref="CredentialHistory.Apply"/> (que lo descartaría por ser nueva). Siempre con un id
    /// nuevo: nunca se escribe encima de otra.
    /// </summary>
    public async Task<VaultCredential> RestoreCredentialAsync(
        string? categoryId, CredentialData data, CancellationToken ct = default)
    {
        string id = NewId();
        var now = DateTimeOffset.UtcNow;
        var payload = VaultItemCipher.Encrypt(data, _key, VaultAad.Credential(_scope, id));

        await _db.CreateAsync($"{CredentialsPath}/{id}", new Dictionary<string, object?>
        {
            ["categoria_id"] = categoryId,
            ["datos"] = EncryptedPayloadMapper.ToMap(payload),
            ["fecha_actualizacion"] = now
        }, ct);

        return new VaultCredential(id, categoryId, data, now);
    }

    /// <summary>
    /// Borra el historial de una credencial (p. ej. si una contraseña vieja se filtró). Solo se
    /// reescribe el blob cifrado: la fecha de última modificación no cambia.
    /// </summary>
    public async Task<VaultCredential> ClearCredentialHistoryAsync(VaultCredential credential, CancellationToken ct = default)
    {
        var data = credential.Data with { History = null };
        var payload = VaultItemCipher.Encrypt(data, _key, VaultAad.Credential(_scope, credential.Id));

        await _db.UpdateAsync($"{CredentialsPath}/{credential.Id}", new Dictionary<string, object?>
        {
            ["datos"] = EncryptedPayloadMapper.ToMap(payload)
        }, ct);

        return credential with { Data = data };
    }

    public Task DeleteCredentialAsync(string id, CancellationToken ct = default) =>
        _db.DeleteAsync($"{CredentialsPath}/{id}", ct);

    public void Dispose() => _key.Dispose();

    // ─── Internos ────────────────────────────────────────────────────────────

    private bool TryDecrypt<T>(FirestoreDocument doc, string associatedData, out T value)
    {
        try
        {
            value = VaultItemCipher.Decrypt<T>(EncryptedPayloadMapper.FromMap(doc.GetMap("datos")), _key, associatedData);
            return true;
        }
        catch (Exception e) when (e is CryptographicException or InvalidDataException or FormatException)
        {
            value = default!;
            return false;
        }
    }

    private static string NewId() => Guid.NewGuid().ToString("N");
}
