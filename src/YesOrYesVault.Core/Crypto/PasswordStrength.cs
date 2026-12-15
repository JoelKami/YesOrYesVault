namespace YesOrYesVault.Core.Crypto;

/// <summary>
/// Nivel de una contraseña: 0 = vacía, 1 = débil, 2 = regular, 3 = fuerte, 4 = muy fuerte,
/// 5 = ultra fuerte, 6 = irrompible.
/// </summary>
public sealed record PasswordStrengthResult(int Score, string Label, string Detail);

/// <summary>
/// Estimación sencilla de qué tan fuerte es una contraseña, para orientar al usuario (no es una
/// garantía). Se calculan los bits de entropía según la longitud y los tipos de carácter, y se
/// penalizan palabras y secuencias comunes y los caracteres repetidos.
/// </summary>
public static class PasswordStrength
{
    /// <summary>Detalle cuando la contraseña contiene una palabra o secuencia común.</summary>
    public const string CommonWordDetail = "contiene una palabra o secuencia común";

    /// <summary>Detalle cuando tiene 3 o más caracteres iguales seguidos.</summary>
    public const string RepeatedDetail = "tiene caracteres repetidos";

    // Palabras y secuencias muy usadas (se comparan en minúsculas y con los cambios típicos 4→a, 0→o…)
    private static readonly string[] CommonFragments =
    [
        "password", "contrasena", "qwerty", "asdf", "zxcv", "123456", "1234", "abc123", "111111",
        "admin", "welcome", "letmein", "iloveyou", "teamo", "monkey", "dragon", "football", "futbol",
        "hola", "amor", "mexico", "secret", "secreto", "login", "usuario"
    ];

    public static PasswordStrengthResult Evaluate(string? password)
    {
        if (string.IsNullOrEmpty(password)) return new(0, "", "");

        int pool = 0;
        if (password.Any(char.IsLower)) pool += 26;
        if (password.Any(char.IsUpper)) pool += 26;
        if (password.Any(char.IsDigit)) pool += 10;
        if (password.Any(c => !char.IsLetterOrDigit(c))) pool += 32;

        double bits = password.Length * Math.Log2(Math.Max(pool, 2));
        string? problem = null;

        string normalized = Normalize(password);
        if (CommonFragments.Any(normalized.Contains))
        {
            bits -= 25;
            problem = CommonWordDetail;
        }

        if (HasRun(password, 3))
        {
            bits -= 10;
            problem ??= RepeatedDetail;
        }

        if (password.Length < 10) problem ??= "es muy corta";

        // Cortes en bits pensados para que, con los 4 tipos de carácter (~6.55 bits c/u),
        // 15 caracteres sea "Fuerte", 25 "Muy fuerte", 40 "Ultra fuerte" y 50 "Irrompible".
        int score = bits switch
        {
            < 52 => 1,
            < 98 => 2,
            < 163 => 3,
            < 262 => 4,
            < 327 => 5,
            _ => 6
        };

        // Una contraseña con un problema conocido nunca pasa de "Regular"
        if (problem is not null) score = Math.Min(score, 2);

        string label = score switch
        {
            1 => "Débil",
            2 => "Regular",
            3 => "Fuerte",
            4 => "Muy fuerte",
            5 => "Ultra fuerte",
            _ => "Irrompible"
        };

        return new(score, label, problem ?? $"{password.Length} caracteres");
    }

    private static string Normalize(string password) => new(password.ToLowerInvariant().Select(c => c switch
    {
        '4' or '@' => 'a',
        '3' => 'e',
        '1' or '!' => 'i',
        '0' => 'o',
        '5' or '$' => 's',
        '7' => 't',
        'ñ' => 'n',
        _ => c
    }).ToArray());

    private static bool HasRun(string text, int length)
    {
        int run = 1;
        for (int i = 1; i < text.Length; i++)
        {
            run = text[i] == text[i - 1] ? run + 1 : 1;
            if (run >= length) return true;
        }
        return false;
    }
}
