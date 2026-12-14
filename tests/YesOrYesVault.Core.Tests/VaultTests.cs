using System.Security.Cryptography;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Core.Vault;

namespace YesOrYesVault.Core.Tests;

public class VaultTests
{
    private static readonly string Scope = VaultAad.PersonalScope("uid1");

    private static CredentialData SampleCredential() =>
        new("Netflix", "joel@correo.com", "s3cr3t-P4ss!", "https://netflix.com", "Cuenta familiar");

    [Fact]
    public void Credencial_RoundTrip()
    {
        using var key = SymmetricKey.Generate();
        var original = SampleCredential();

        var payload = VaultItemCipher.Encrypt(original, key, VaultAad.Credential(Scope, "cred1"));
        var restored = VaultItemCipher.Decrypt<CredentialData>(payload, key, VaultAad.Credential(Scope, "cred1"));

        Assert.Equal(original, restored);
    }

    [Fact]
    public void Credencial_NoRevelaNadaEnElCifrado()
    {
        using var key = SymmetricKey.Generate();
        var payload = VaultItemCipher.Encrypt(SampleCredential(), key, VaultAad.Credential(Scope, "cred1"));

        string raw = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(payload.CipherText));
        Assert.DoesNotContain("Netflix", raw);
        Assert.DoesNotContain("s3cr3t", raw);
    }

    [Fact]
    public void Credencial_CopiadaAOtroDocumento_NoSeDescifra()
    {
        using var key = SymmetricKey.Generate();
        var payload = VaultItemCipher.Encrypt(SampleCredential(), key, VaultAad.Credential(Scope, "cred1"));

        Assert.ThrowsAny<CryptographicException>(() =>
            VaultItemCipher.Decrypt<CredentialData>(payload, key, VaultAad.Credential(Scope, "cred2")));
    }

    [Fact]
    public void Credencial_CopiadaAOtraBoveda_NoSeDescifra()
    {
        using var key = SymmetricKey.Generate();
        var payload = VaultItemCipher.Encrypt(SampleCredential(), key, VaultAad.Credential(Scope, "cred1"));
        string otraBoveda = VaultAad.PersonalScope("uid2");

        Assert.ThrowsAny<CryptographicException>(() =>
            VaultItemCipher.Decrypt<CredentialData>(payload, key, VaultAad.Credential(otraBoveda, "cred1")));
    }

    [Fact]
    public void Categoria_RoundTrip()
    {
        using var key = SymmetricKey.Generate();
        var payload = VaultItemCipher.Encrypt(new CategoryData("Escuela"), key, VaultAad.Category(Scope, "cat1"));

        Assert.Equal("Escuela",
            VaultItemCipher.Decrypt<CategoryData>(payload, key, VaultAad.Category(Scope, "cat1")).Name);
    }

    [Fact]
    public void GeneradorDeContraseñas_CumpleLongitudYVariedad()
    {
        for (int i = 0; i < 50; i++)
        {
            string password = PasswordGenerator.Generate();

            Assert.Equal(PasswordGenerator.DefaultLength, password.Length);
            Assert.Contains(password, char.IsLower);
            Assert.Contains(password, char.IsUpper);
            Assert.Contains(password, char.IsDigit);
            Assert.Contains(password, c => !char.IsLetterOrDigit(c));
        }
    }

    [Fact]
    public void GeneradorDeContraseñas_NoRepite()
    {
        var generated = Enumerable.Range(0, 100).Select(_ => PasswordGenerator.Generate()).ToHashSet();
        Assert.Equal(100, generated.Count);
    }
}
