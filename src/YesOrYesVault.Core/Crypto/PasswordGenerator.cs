using System.Security.Cryptography;

namespace YesOrYesVault.Core.Crypto;

/// <summary>Opciones del generador. Por defecto: 20 caracteres, todos los tipos y sin caracteres parecidos.</summary>
public sealed record PasswordOptions(
    int Length = PasswordGenerator.DefaultLength,
    bool Uppercase = true,
    bool Lowercase = true,
    bool Digits = true,
    bool Symbols = true,
    bool AvoidAmbiguous = true)
{
    public bool HasAnySet => Uppercase || Lowercase || Digits || Symbols;
}

/// <summary>Generador de contraseñas aleatorias con el RNG criptográfico del sistema.</summary>
public static class PasswordGenerator
{
    // Sin los caracteres que se confunden al leerlos (l/1/I, O/0)
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string DigitSet = "23456789";
    private const string SymbolSet = "!@#$%&*-_=+?";

    // Se agregan solo si no se pide evitarlos
    private const string AmbiguousLower = "l";
    private const string AmbiguousUpper = "IO";
    private const string AmbiguousDigits = "01";

    public const int DefaultLength = 20;
    public const int MinLength = 8;
    public const int MaxLength = 64;

    /// <summary>Genera con las opciones por defecto (compatibilidad con el código existente).</summary>
    public static string Generate(int length = DefaultLength) => Generate(new PasswordOptions(Length: length));

    /// <summary>
    /// Genera una contraseña con al menos un carácter de cada tipo elegido.
    /// </summary>
    public static string Generate(PasswordOptions options)
    {
        if (options.Length is < MinLength or > MaxLength)
            throw new ArgumentOutOfRangeException(nameof(options), $"La longitud debe estar entre {MinLength} y {MaxLength}.");
        if (!options.HasAnySet)
            throw new ArgumentException("Hay que elegir al menos un tipo de carácter.", nameof(options));

        bool ambiguousOk = !options.AvoidAmbiguous;
        var sets = new List<string>();
        if (options.Lowercase) sets.Add(Lower + (ambiguousOk ? AmbiguousLower : ""));
        if (options.Uppercase) sets.Add(Upper + (ambiguousOk ? AmbiguousUpper : ""));
        if (options.Digits) sets.Add(DigitSet + (ambiguousOk ? AmbiguousDigits : ""));
        if (options.Symbols) sets.Add(SymbolSet);

        string all = string.Concat(sets);
        while (true)
        {
            string candidate = RandomNumberGenerator.GetString(all, options.Length);
            if (sets.All(set => candidate.Any(set.Contains))) return candidate;
        }
    }
}
