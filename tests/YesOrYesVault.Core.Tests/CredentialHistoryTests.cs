using System.Text;
using YesOrYesVault.Core.Crypto;
using YesOrYesVault.Core.Vault;

namespace YesOrYesVault.Core.Tests;

public class CredentialHistoryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static VaultCredential Stored(string password, IReadOnlyList<CredentialVersion>? history = null, string? category = "cat") =>
        new("id1", category, new CredentialData("Netflix", "pepe", password, "https://netflix.com", "", history), T0);

    [Fact]
    public void Nueva_no_tiene_historial()
    {
        var result = CredentialHistory.Apply(null, new CredentialData("A", "u", "p", "", ""), null);

        Assert.Null(result.History);
    }

    [Fact]
    public void Sin_cambios_no_agrega_version()
    {
        var stored = Stored("vieja");

        var result = CredentialHistory.Apply(stored, stored.Data with { History = null }, "cat");

        Assert.Null(result.History);
    }

    [Fact]
    public void Con_cambio_guarda_la_version_anterior_completa()
    {
        var stored = Stored("vieja");

        var result = CredentialHistory.Apply(stored, stored.Data with { Password = "nueva", History = null }, "cat");

        var version = Assert.Single(result.History!);
        Assert.Equal("vieja", version.Password);
        Assert.Equal("pepe", version.Username);
        Assert.Equal("cat", version.CategoryId);
        Assert.Equal(T0, version.SavedAt);
        Assert.Equal("nueva", result.Password);
    }

    [Fact]
    public void Cambiar_solo_la_categoria_cuenta_como_cambio()
    {
        var stored = Stored("p");

        var result = CredentialHistory.Apply(stored, stored.Data, "otra");

        Assert.Single(result.History!);
    }

    [Fact]
    public void La_mas_reciente_va_primero_y_se_recorta_al_maximo()
    {
        var history = Enumerable.Range(1, CredentialHistory.MaxVersions)
            .Select(i => new CredentialVersion("Netflix", "pepe", $"v{i}", "", "", null, T0.AddDays(-i)))
            .ToList();
        var stored = Stored("actual", history);

        var result = CredentialHistory.Apply(stored, stored.Data with { Password = "nueva" }, "cat");

        Assert.Equal(CredentialHistory.MaxVersions, result.History!.Count);
        Assert.Equal("actual", result.History[0].Password);
        Assert.DoesNotContain(result.History, v => v.Password == $"v{CredentialHistory.MaxVersions}");
    }

    [Fact]
    public void Campos_cambiados_se_detectan()
    {
        var older = new CredentialVersion("A", "u1", "p1", "x", "", null, T0);
        var newer = older with { Password = "p2", Username = "u2" };

        Assert.Equal(new[] { "Contraseña", "Usuario" }, CredentialHistory.ChangedFields(older, newer));
    }

    [Fact]
    public void Historial_viaja_cifrado_con_la_credencial()
    {
        using var key = SymmetricKey.Generate();
        var data = new CredentialData("A", "u", "nueva", "", "",
            [new CredentialVersion("A", "u", "vieja", "", "", null, T0)]);

        var payload = VaultItemCipher.Encrypt(data, key, "aad");
        var back = VaultItemCipher.Decrypt<CredentialData>(payload, key, "aad");

        Assert.Equal("vieja", Assert.Single(back.History!).Password);
    }

    [Fact]
    public void Credencial_guardada_antes_del_historial_se_lee_sin_historial()
    {
        using var key = SymmetricKey.Generate();
        // JSON con el formato viejo (sin "History")
        byte[] oldJson = Encoding.UTF8.GetBytes(
            """{"Title":"A","Username":"u","Password":"p","Url":"","Notes":""}""");
        var payload = AesGcmCipher.Encrypt(oldJson, key, "aad");

        var data = VaultItemCipher.Decrypt<CredentialData>(payload, key, "aad");

        Assert.Equal("p", data.Password);
        Assert.Null(data.History);
    }
}
