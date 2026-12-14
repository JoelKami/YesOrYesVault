namespace YesOrYesVault.Core.Vault;

/// <summary>
/// Associated data de AES-GCM para los ítems de una bóveda. Ata cada texto cifrado a su
/// bóveda y a su documento: un cifrado copiado a otro documento o a otra bóveda no se descifra.
/// </summary>
public static class VaultAad
{
    public static string PersonalScope(string uid) => $"personal/{uid}";

    public static string SharedScope(string domain, string vaultId) => $"shared/{domain}/{vaultId}";

    public static string VaultInfo(string scope) => $"{scope}/info";

    public static string Category(string scope, string categoryId) => $"{scope}/categoria/{categoryId}";

    public static string Credential(string scope, string credentialId) => $"{scope}/credencial/{credentialId}";
}
