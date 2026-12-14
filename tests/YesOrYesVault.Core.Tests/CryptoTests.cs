using System.Security.Cryptography;
using YesOrYesVault.Core.Crypto;

namespace YesOrYesVault.Core.Tests;

public class CryptoTests
{
    // Parámetros mínimos para que los tests corran rápido. Nunca usar en la app!!!
    private static readonly KdfParameters FastKdf = new(MemoryKiB: 1024, Iterations: 1, Parallelism: 1);

    private static byte[] FakeChipSecret() => RandomNumberGenerator.GetBytes(32);

    // ─── AES-GCM ─────────────────────────────────────────────────────────────

    [Fact]
    public void AesGcm_RoundTrip()
    {
        using var key = SymmetricKey.Generate();
        var payload = AesGcmCipher.EncryptString("netflix: hunter2", key, "vault1:cred1");

        Assert.Equal("netflix: hunter2", AesGcmCipher.DecryptString(payload, key, "vault1:cred1"));
    }

    [Fact]
    public void AesGcm_UsaNonceDistintoCadaVez()
    {
        using var key = SymmetricKey.Generate();
        var a = AesGcmCipher.EncryptString("igual", key);
        var b = AesGcmCipher.EncryptString("igual", key);

        Assert.NotEqual(a.Iv, b.Iv);
        Assert.NotEqual(a.CipherText, b.CipherText);
    }

    [Fact]
    public void AesGcm_FallaConAssociatedDataDistinto()
    {
        using var key = SymmetricKey.Generate();
        var payload = AesGcmCipher.EncryptString("secreto", key, "vault1:cred1");

        Assert.ThrowsAny<CryptographicException>(() => AesGcmCipher.DecryptString(payload, key, "vault1:cred2"));
    }

    [Fact]
    public void AesGcm_FallaConClaveIncorrecta()
    {
        using var key = SymmetricKey.Generate();
        using var otra = SymmetricKey.Generate();
        var payload = AesGcmCipher.EncryptString("secreto", key);

        Assert.ThrowsAny<CryptographicException>(() => AesGcmCipher.DecryptString(payload, otra));
    }

    [Fact]
    public void AesGcm_DetectaTextoCifradoAlterado()
    {
        using var key = SymmetricKey.Generate();
        var payload = AesGcmCipher.EncryptString("secreto", key);

        byte[] bytes = Convert.FromBase64String(payload.CipherText);
        bytes[0] ^= 0x01;
        var alterado = payload with { CipherText = Convert.ToBase64String(bytes) };

        Assert.ThrowsAny<CryptographicException>(() => AesGcmCipher.DecryptString(alterado, key));
    }

    [Fact]
    public void SymmetricKey_NoSePuedeUsarDespuesDeDispose()
    {
        var key = SymmetricKey.Generate();
        key.Dispose();

        Assert.Throws<ObjectDisposedException>(() => AesGcmCipher.EncryptString("x", key));
    }

    // ─── Sobre digital ───────────────────────────────────────────────────────

    [Fact]
    public void Sobre_RoundTrip()
    {
        using var usuario = UserKeyPair.Generate();
        using var claveBoveda = SymmetricKey.Generate();
        var credencial = AesGcmCipher.EncryptString("facebook: pass", claveBoveda);

        string sobre = DigitalEnvelope.Seal(claveBoveda, usuario.ExportPublicKeyPem());
        using var abierta = DigitalEnvelope.Open(sobre, usuario);

        Assert.Equal("facebook: pass", AesGcmCipher.DecryptString(credencial, abierta));
    }

    [Fact]
    public void Sobre_OtroUsuarioNoLoPuedeAbrir()
    {
        using var dueño = UserKeyPair.Generate();
        using var intruso = UserKeyPair.Generate();
        using var clave = SymmetricKey.Generate();

        string sobre = DigitalEnvelope.Seal(clave, dueño.ExportPublicKeyPem());

        Assert.ThrowsAny<CryptographicException>(() => DigitalEnvelope.Open(sobre, intruso));
    }

    [Fact]
    public void BovedaCompartida_DosMiembrosObtienenLaMismaClave()
    {
        using var admin = UserKeyPair.Generate();
        using var miembro = UserKeyPair.Generate();
        using var claveGrupo = SymmetricKey.Generate();
        var credencial = AesGcmCipher.EncryptString("wifi oficina", claveGrupo);

        string sobreAdmin = DigitalEnvelope.Seal(claveGrupo, admin.ExportPublicKeyPem());

        // El admin abre SU sobre y vuelve a sellar la clave para el nuevo miembro
        using (var claveDelAdmin = DigitalEnvelope.Open(sobreAdmin, admin))
        {
            string sobreMiembro = DigitalEnvelope.Seal(claveDelAdmin, miembro.ExportPublicKeyPem());
            using var claveDelMiembro = DigitalEnvelope.Open(sobreMiembro, miembro);

            Assert.Equal("wifi oficina", AesGcmCipher.DecryptString(credencial, claveDelMiembro));
        }
    }

    // ─── Clave maestra (Argon2id) ────────────────────────────────────────────

    [Fact]
    public void ClaveMaestra_EsDeterminista_EIgnoraMayusculasDelCorreo()
    {
        using var a = MasterKeyDerivation.Derive("Contraseña-Fuerte-123", "Joel@Empresa.com", FastKdf);
        using var b = MasterKeyDerivation.Derive("Contraseña-Fuerte-123", "  joel@empresa.com ", FastKdf);

        Assert.Equal(a.AuthKey, b.AuthKey);
    }

    [Fact]
    public void ClaveMaestra_CambiaConLaContraseñaYConElCorreo()
    {
        using var baseKeys = MasterKeyDerivation.Derive("pass-uno", "a@x.com", FastKdf);
        using var otraPass = MasterKeyDerivation.Derive("pass-dos", "a@x.com", FastKdf);
        using var otroCorreo = MasterKeyDerivation.Derive("pass-uno", "b@x.com", FastKdf);

        Assert.NotEqual(baseKeys.AuthKey, otraPass.AuthKey);
        Assert.NotEqual(baseKeys.AuthKey, otroCorreo.AuthKey);
    }

    // ─── Protección de la llave privada ──────────────────────────────────────

    [Fact]
    public void LlavePrivada_RoundTripConContraseñaYChip()
    {
        using var usuario = UserKeyPair.Generate();
        using var master = MasterKeyDerivation.Derive("pass", "a@x.com", FastKdf);
        byte[] chip = FakeChipSecret();
        string ctx = PrivateKeyProtector.DeviceContext("uid1", "dell");

        var blob = PrivateKeyProtector.Protect(usuario, master.EncryptionKey, chip, ctx);
        using var recuperada = PrivateKeyProtector.Unprotect(blob, master.EncryptionKey, chip, ctx);

        Assert.Equal(usuario.ExportPublicKeyPem(), recuperada.ExportPublicKeyPem());
    }

    [Fact]
    public void LlavePrivada_ContraseñaCorrectaPeroSinChip_Falla()
    {
        // El escenario clave: roban la base de datos Y adivinan la contraseña.
        using var usuario = UserKeyPair.Generate();
        using var master = MasterKeyDerivation.Derive("pass", "a@x.com", FastKdf);
        string ctx = PrivateKeyProtector.DeviceContext("uid1", "dell");

        var blob = PrivateKeyProtector.Protect(usuario, master.EncryptionKey, FakeChipSecret(), ctx);

        Assert.ThrowsAny<CryptographicException>(() =>
            PrivateKeyProtector.Unprotect(blob, master.EncryptionKey, FakeChipSecret(), ctx));
    }

    [Fact]
    public void LlavePrivada_ChipCorrectoPeroContraseñaIncorrecta_Falla()
    {
        using var usuario = UserKeyPair.Generate();
        using var buena = MasterKeyDerivation.Derive("pass", "a@x.com", FastKdf);
        using var mala = MasterKeyDerivation.Derive("otra", "a@x.com", FastKdf);
        byte[] chip = FakeChipSecret();
        string ctx = PrivateKeyProtector.DeviceContext("uid1", "dell");

        var blob = PrivateKeyProtector.Protect(usuario, buena.EncryptionKey, chip, ctx);

        Assert.ThrowsAny<CryptographicException>(() =>
            PrivateKeyProtector.Unprotect(blob, mala.EncryptionKey, chip, ctx));
    }

    [Fact]
    public void LlavePrivada_BlobMovidoAOtroDispositivo_Falla()
    {
        using var usuario = UserKeyPair.Generate();
        using var master = MasterKeyDerivation.Derive("pass", "a@x.com", FastKdf);
        byte[] chip = FakeChipSecret();

        var blob = PrivateKeyProtector.Protect(usuario, master.EncryptionKey, chip,
            PrivateKeyProtector.DeviceContext("uid1", "dell"));

        Assert.ThrowsAny<CryptographicException>(() =>
            PrivateKeyProtector.Unprotect(blob, master.EncryptionKey, chip,
                PrivateKeyProtector.DeviceContext("uid1", "escritorio")));
    }

    // ─── Código de recuperación ──────────────────────────────────────────────

    [Fact]
    public void CodigoRecuperacion_TieneFormatoYSeParseaTolerante()
    {
        string code = RecoveryCode.Generate();

        Assert.Matches("^([0-9A-HJKMNP-TV-Z]{4}-){7}[0-9A-HJKMNP-TV-Z]{4}$", code);

        byte[] original = RecoveryCode.Parse(code);
        byte[] escritoAMano = RecoveryCode.Parse(code.ToLowerInvariant().Replace("-", " "));

        Assert.Equal(RecoveryCode.ByteLength, original.Length);
        Assert.Equal(original, escritoAMano);
    }

    [Fact]
    public void CodigoRecuperacion_RechazaLongitudIncorrecta()
    {
        Assert.Throws<FormatException>(() => RecoveryCode.Parse("ABCD-EFGH"));
    }

    [Fact]
    public void LlavePrivada_SeRecuperaConCodigoDeRecuperacion()
    {
        using var usuario = UserKeyPair.Generate();
        using var master = MasterKeyDerivation.Derive("pass", "a@x.com", FastKdf);
        string code = RecoveryCode.Generate();
        string ctx = PrivateKeyProtector.RecoveryContext("uid1");

        var blob = PrivateKeyProtector.Protect(usuario, master.EncryptionKey, RecoveryCode.Parse(code), ctx);
        using var recuperada = PrivateKeyProtector.Unprotect(blob, master.EncryptionKey, RecoveryCode.Parse(code), ctx);

        Assert.Equal(usuario.ExportPublicKeyPem(), recuperada.ExportPublicKeyPem());
    }
}
