using YesOrYesVault.Core.Crypto;

namespace YesOrYesVault.Infrastructure.Firestore;

/// <summary>Conversión entre <see cref="EncryptedPayload"/> y el map <c>{cipherText, iv}</c> de Firestore.</summary>
internal static class EncryptedPayloadMapper
{
    public static Dictionary<string, object?> ToMap(EncryptedPayload payload) => new()
    {
        ["cipherText"] = payload.CipherText,
        ["iv"] = payload.Iv
    };

    public static EncryptedPayload FromMap(IReadOnlyDictionary<string, object?> map) =>
        new(map.GetValueOrDefault("cipherText") as string ?? throw new InvalidDataException("Falta cipherText."),
            map.GetValueOrDefault("iv") as string ?? throw new InvalidDataException("Falta iv."));
}
