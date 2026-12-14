using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Firestore;

namespace YesOrYesVault.Infrastructure.Vault;

/// <summary>Abre bóvedas: lee el sobre digital y lo abre con la llave privada de la sesión.</summary>
public sealed class VaultService
{
    private readonly FirestoreClient _db;

    public VaultService(FirestoreClient db) => _db = db;

    public async Task<PersonalVault> OpenPersonalVaultAsync(VaultSession session, CancellationToken ct = default)
    {
        string path = FirestorePaths.BovedaPersonal(session.Domain, session.Uid);
        var doc = await _db.GetAsync(path, ct)
                  ?? throw new AccountException("La bóveda personal no existe. Vuelve a iniciar sesión.");

        string envelope = doc.GetString("sobre_digital_personal")
                          ?? throw new AccountException("La bóveda personal no tiene sobre digital.");

        var vaultKey = DigitalEnvelope.Open(envelope, session.Keys);
        return new PersonalVault(_db, vaultKey, path, VaultAad.PersonalScope(session.Uid));
    }
}
