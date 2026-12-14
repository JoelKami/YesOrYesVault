using System.Security.Cryptography;

namespace YesOrYesVault.Core.Crypto;

/// <summary>Generador de contraseñas aleatorias con el RNG criptográfico del sistema.</summary>
public static class PasswordGenerator
{
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";   // sin l (se confunde con 1)
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";    // sin I ni O
    private const string Digits = "23456789";                  // sin 0 ni 1
    private const string Symbols = "!@#$%&*-_=+?";

    public const int DefaultLength = 20;

    /// <summary>
    /// Genera una contraseña con al menos una minúscula, una mayúscula, un dígito y un símbolo.
    /// </summary>
    public static string Generate(int length = DefaultLength)
    {
        if (length < 8) throw new ArgumentOutOfRangeException(nameof(length), "Mínimo 8 caracteres.");

        const string all = Lower + Upper + Digits + Symbols;
        while (true)
        {
            string candidate = RandomNumberGenerator.GetString(all, length);
            if (candidate.Any(Lower.Contains)
                && candidate.Any(Upper.Contains)
                && candidate.Any(Digits.Contains)
                && candidate.Any(Symbols.Contains))
            {
                return candidate;
            }
        }
    }
}
