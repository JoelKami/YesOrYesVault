using System.Security.Cryptography;
using System.Text;

namespace YesOrYesVault.Core.Crypto;

/// <summary>
/// Código de recuperación: 160 bits aleatorios en Base32 de Crockford, en 8 grupos de 4.
/// Ejemplo: <c>7K2M-QX9P-...</c>
///
/// Crockford evita confusiones al copiarlo a mano: no usa I, L, O ni U, y al leerlo
/// acepta minúsculas, espacios y guiones, y trata O como 0 e I/L como 1.
/// </summary>
public static class RecoveryCode
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const int ByteLength = 20; // 160 bits → 32 caracteres exactos
    private const int CharLength = 32;
    private const int GroupSize = 4;

    /// <summary>Genera un código nuevo listo para mostrar al usuario (una sola vez).</summary>
    public static string Generate()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(ByteLength);
        try
        {
            return Format(Encode(bytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>
    /// Convierte el código escrito por el usuario en los bytes que se usan como segundo factor.
    /// El llamador debe limpiarlos al terminar.
    /// </summary>
    public static byte[] Parse(string code)
    {
        var normalized = new StringBuilder(CharLength);
        foreach (char raw in code)
        {
            char c = char.ToUpperInvariant(raw);
            if (c is '-' or ' ') continue;
            normalized.Append(c switch
            {
                'O' => '0',
                'I' or 'L' => '1',
                _ => c
            });
        }

        if (normalized.Length != CharLength)
            throw new FormatException($"El código de recuperación debe tener {CharLength} caracteres.");

        byte[] result = new byte[ByteLength];
        int buffer = 0, bits = 0, index = 0;
        for (int i = 0; i < normalized.Length; i++)
        {
            int value = Alphabet.IndexOf(normalized[i]);
            if (value < 0)
                throw new FormatException($"Carácter no válido en el código de recuperación: '{normalized[i]}'.");

            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                result[index++] = (byte)(buffer >> bits);
                buffer &= (1 << bits) - 1;
            }
        }
        return result;
    }

    private static string Encode(byte[] data)
    {
        var sb = new StringBuilder(CharLength);
        int buffer = 0, bits = 0;
        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                sb.Append(Alphabet[(buffer >> bits) & 31]);
            }
            buffer &= (1 << bits) - 1;
        }
        return sb.ToString();
    }

    private static string Format(string raw) =>
        string.Join('-', Enumerable.Range(0, raw.Length / GroupSize).Select(i => raw.Substring(i * GroupSize, GroupSize)));
}
