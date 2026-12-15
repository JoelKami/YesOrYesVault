using System.Security.Cryptography;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Firestore;
using YesOrYesVault.Infrastructure.Organizations;

namespace YesOrYesVault.Infrastructure.Vault;

/// <summary>Bóveda compartida en la barra lateral (nombre ya descifrado).</summary>
public sealed record SharedVaultSummary(string Id, string Name, int MemberCount, string CreatorUid);

/// <summary>
/// Apertura y administración de bóvedas.
///
/// Bóveda compartida en Firestore:
///   orgs/{orgId}/bovedas_compartidas/{id}
///     nombre_cifrado{cipherText, iv}, creador_uid, miembros[], sobres_digitales{uid: sobre},
///     version_clave, fecha_creacion
///     categorias/… y credenciales/… (igual que la personal)
/// </summary>
public sealed class VaultService
{
    /// <summary>Límite de escrituras por commit de Firestore.</summary>
    private const int MaxWritesPerCommit = 500;

    private readonly FirestoreClient _db;

    public VaultService(FirestoreClient db) => _db = db;

    // ═════════════════════════════════════════════════════════════════════════
    // Bóveda personal (independiente de las organizaciones)
    // ═════════════════════════════════════════════════════════════════════════

    public async Task<OpenedVault> OpenPersonalVaultAsync(VaultSession session, CancellationToken ct = default)
    {
        string path = FirestorePaths.BovedaPersonal(session.Uid);
        var doc = await _db.GetAsync(path, ct)
                  ?? throw new AccountException("La bóveda personal no existe. Hay que volver a iniciar sesión.");

        string envelope = doc.GetString("sobre_digital_personal")
                          ?? throw new AccountException("La bóveda personal no tiene sobre digital.");

        var vaultKey = DigitalEnvelope.Open(envelope, session.Keys);
        return new OpenedVault(_db, vaultKey, path, VaultAad.PersonalScope(session.Uid),
            id: "personal", name: "Mi bóveda", isShared: false);
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Bóvedas compartidas: listar, abrir, crear
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>Solo las bóvedas de la organización donde el usuario es miembro.</summary>
    public async Task<IReadOnlyList<SharedVaultSummary>> ListSharedVaultsAsync(
        VaultSession session, string orgId, CancellationToken ct = default)
    {
        var docs = await _db.QueryArrayContainsAsync(
            FirestorePaths.Org(orgId), FirestorePaths.BovedasCompartidasCollection, "miembros", session.Uid, ct);

        var vaults = new List<SharedVaultSummary>();
        foreach (var doc in docs)
        {
            string name;
            try
            {
                using var key = OpenEnvelope(doc, session);
                name = ReadName(doc, key, VaultAad.SharedScope(orgId, doc.Id));
            }
            catch (Exception e) when (e is CryptographicException or AccountException or InvalidDataException)
            {
                name = "⚠️ Bóveda ilegible";
            }

            vaults.Add(new SharedVaultSummary(
                doc.Id, name, doc.GetStringList("miembros").Count, doc.GetString("creador_uid") ?? ""));
        }

        return vaults.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<OpenedVault> OpenSharedVaultAsync(
        VaultSession session, string orgId, string vaultId, CancellationToken ct = default)
    {
        string path = FirestorePaths.BovedaCompartida(orgId, vaultId);
        var doc = await _db.GetAsync(path, ct)
                  ?? throw new AccountException("La bóveda ya no existe o ya no se tiene acceso a ella.");

        var key = OpenEnvelope(doc, session);
        try
        {
            string scope = VaultAad.SharedScope(orgId, vaultId);
            return new OpenedVault(_db, key, path, scope, vaultId, ReadName(doc, key, scope), isShared: true);
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    /// <summary>Crea una bóveda compartida con el admin como único miembro.</summary>
    public async Task<SharedVaultSummary> CreateSharedVaultAsync(
        VaultSession admin, string orgId, string name, CancellationToken ct = default)
    {
        string id = Guid.NewGuid().ToString("N");
        string scope = VaultAad.SharedScope(orgId, id);
        using var key = SymmetricKey.Generate();

        await _db.CreateAsync(FirestorePaths.BovedaCompartida(orgId, id), new Dictionary<string, object?>
        {
            ["nombre_cifrado"] = EncryptedPayloadMapper.ToMap(
                VaultItemCipher.Encrypt(new VaultInfoData(name.Trim()), key, VaultAad.VaultInfo(scope))),
            ["creador_uid"] = admin.Uid,
            ["miembros"] = new List<object?> { admin.Uid },
            ["sobres_digitales"] = new Dictionary<string, object?>
            {
                [admin.Uid] = DigitalEnvelope.Seal(key, admin.Keys.ExportPublicKeyPem())
            },
            ["version_clave"] = 1L,
            ["fecha_creacion"] = DateTimeOffset.UtcNow
        }, ct);

        return new SharedVaultSummary(id, name.Trim(), 1, admin.Uid);
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Miembros de una bóveda
    // ═════════════════════════════════════════════════════════════════════════

    public async Task<IReadOnlyList<string>> GetMemberUidsAsync(
        string orgId, string vaultId, CancellationToken ct = default)
    {
        var doc = await _db.GetAsync(FirestorePaths.BovedaCompartida(orgId, vaultId), ct)
                  ?? throw new AccountException("La bóveda ya no existe.");
        return doc.GetStringList("miembros");
    }

    /// <summary>
    /// Agrega un miembro: quien lo agrega abre SU sobre y vuelve a sellar la misma clave
    /// con la llave pública del nuevo miembro. El contenido no se toca.
    /// </summary>
    public async Task AddMemberAsync(
        VaultSession admin, string orgId, string vaultId, OrgMember member, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(member.PublicKeyPem)) throw new AccountException("El miembro no tiene llave pública.");

        string path = FirestorePaths.BovedaCompartida(orgId, vaultId);
        var doc = await _db.GetAsync(path, ct) ?? throw new AccountException("La bóveda ya no existe.");
        if (doc.GetStringList("miembros").Contains(member.Uid)) return;

        using var key = OpenEnvelope(doc, admin);
        string envelope = DigitalEnvelope.Seal(key, member.PublicKeyPem);

        await _db.CommitAsync(
        [
            new FirestoreWrite.Set(path, new Dictionary<string, object?>
            {
                ["sobres_digitales"] = new Dictionary<string, object?> { [member.Uid] = envelope }
            })
            {
                UpdateMask = [FieldPath.Of("sobres_digitales", member.Uid)],
                ArrayUnions = [new ArrayUnion("miembros", [member.Uid])],
                MustExist = true
            }
        ], ct);
    }

    /// <summary>
    /// Quita un miembro y ROTA la clave: clave nueva, todo el contenido cifrado de nuevo y
    /// sobres nuevos solo para quienes se quedan. Así, aunque el miembro removido haya guardado
    /// la clave vieja, no puede leer lo que se agregue después. Todo va en un solo commit atómico.
    /// </summary>
    public async Task RemoveMemberAsync(
        VaultSession admin, string orgId, string vaultId, string memberUid, CancellationToken ct = default)
    {
        if (memberUid == admin.Uid)
            throw new AccountException("No es posible quitarse a uno mismo de una bóveda.");

        string path = FirestorePaths.BovedaCompartida(orgId, vaultId);
        string scope = VaultAad.SharedScope(orgId, vaultId);
        var doc = await _db.GetAsync(path, ct) ?? throw new AccountException("La bóveda ya no existe.");

        var currentMembers = doc.GetStringList("miembros");
        var remaining = currentMembers.Where(uid => uid != memberUid).ToList();
        if (remaining.Count == currentMembers.Count) return;

        using var oldKey = OpenEnvelope(doc, admin);
        using var newKey = SymmetricKey.Generate();
        var writes = new List<FirestoreWrite>();

        // 1. Volver a cifrar categorías y credenciales (bytes en claro → clave nueva, mismo AAD)
        await ReEncryptCollectionAsync(path, "categorias", id => VaultAad.Category(scope, id), oldKey, newKey, writes, ct);
        await ReEncryptCollectionAsync(path, "credenciales", id => VaultAad.Credential(scope, id), oldKey, newKey, writes, ct);

        // 2. Nombre con la clave nueva
        string name = ReadName(doc, oldKey, scope);
        var encryptedName = VaultItemCipher.Encrypt(new VaultInfoData(name), newKey, VaultAad.VaultInfo(scope));

        // 3. Sobres nuevos solo para quienes se quedan (llave pública desde su membresía en la org)
        var envelopes = new Dictionary<string, object?>();
        foreach (string uid in remaining)
        {
            var member = await _db.GetAsync(FirestorePaths.Miembro(orgId, uid), ct);
            string publicKey = member?.GetString("public_key")
                               ?? throw new AccountException("Un miembro de la bóveda ya no pertenece a la organización.");
            envelopes[uid] = DigitalEnvelope.Seal(newKey, publicKey);
        }

        // 4. Documento de la bóveda
        writes.Add(new FirestoreWrite.Set(path, new Dictionary<string, object?>
        {
            ["miembros"] = remaining.Cast<object?>().ToList(),
            ["sobres_digitales"] = envelopes,
            ["version_clave"] = (doc.GetLong("version_clave") ?? 1) + 1,
            ["nombre_cifrado"] = EncryptedPayloadMapper.ToMap(encryptedName)
        })
        {
            UpdateMask = ["miembros", "sobres_digitales", "version_clave", "nombre_cifrado"],
            MustExist = true
        });

        if (writes.Count > MaxWritesPerCommit)
            throw new AccountException("La bóveda tiene demasiados elementos para rotar la clave en una sola operación.");

        await _db.CommitAsync(writes, ct);
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Internos
    // ═════════════════════════════════════════════════════════════════════════

    private async Task ReEncryptCollectionAsync(
        string vaultPath, string collection, Func<string, string> aadFor,
        SymmetricKey oldKey, SymmetricKey newKey, List<FirestoreWrite> writes, CancellationToken ct)
    {
        foreach (var item in await _db.ListAsync($"{vaultPath}/{collection}", ct))
        {
            string aad = aadFor(item.Id);
            byte[] plain;
            try
            {
                plain = AesGcmCipher.Decrypt(EncryptedPayloadMapper.FromMap(item.GetMap("datos")), oldKey, aad);
            }
            catch (Exception e) when (e is CryptographicException or InvalidDataException or FormatException)
            {
                // Un ítem ilegible quedaría perdido para siempre con la clave nueva: mejor no rotar
                throw new AccountException("Hay elementos dañados en la bóveda; no se rotó la clave para no perderlos.");
            }

            try
            {
                var payload = AesGcmCipher.Encrypt(plain, newKey, aad);
                writes.Add(new FirestoreWrite.Set($"{vaultPath}/{collection}/{item.Id}",
                    new Dictionary<string, object?> { ["datos"] = EncryptedPayloadMapper.ToMap(payload) })
                {
                    UpdateMask = ["datos"],
                    MustExist = true
                });
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }
        }
    }

    private static SymmetricKey OpenEnvelope(FirestoreDocument vaultDoc, VaultSession session)
    {
        string envelope = vaultDoc.GetMap("sobres_digitales").GetValueOrDefault(session.Uid) as string
                          ?? throw new AccountException("No hay sobre digital para este usuario en la bóveda.");
        return DigitalEnvelope.Open(envelope, session.Keys);
    }

    private static string ReadName(FirestoreDocument vaultDoc, SymmetricKey key, string scope)
    {
        var encrypted = vaultDoc.GetMap("nombre_cifrado");
        if (encrypted.Count == 0) return "Sin nombre";

        return VaultItemCipher.Decrypt<VaultInfoData>(
            EncryptedPayloadMapper.FromMap(encrypted), key, VaultAad.VaultInfo(scope)).Name;
    }
}
