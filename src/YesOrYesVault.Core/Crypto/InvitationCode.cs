using System.Security.Cryptography;
using System.Text;

namespace YesOrYesVault.Core.Crypto;

/// <summary>
/// Código de invitación a una organización: 120 bits aleatorios en Base32 de Crockford,
/// en 6 grupos de 4 (ej. <c>7K2M-QX9P-…</c>). Imposible de adivinar por fuerza bruta.
///
/// La forma normalizada (24 caracteres, sin guiones, en mayúsculas) es el id del documento
/// en Firestore; la forma con guiones es la que se muestra y se comparte.
/// </summary>
public static class InvitationCode
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int ByteLength = 15;   // 120 bits → 24 caracteres exactos
    private const int CharLength = 24;
    private const int GroupSize = 4;

    /// <summary>Genera un código nuevo con guiones, listo para compartir.</summary>
    public static string Generate()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(ByteLength);
        return Format(Encode(bytes));
    }

    /// <summary>
    /// Forma normalizada (id del documento). Acepta minúsculas, espacios y guiones,
    /// y trata O como 0 e I/L como 1. Lanza <see cref="FormatException"/> si no es válido.
    /// </summary>
    public static string Normalize(string code)
    {
        var normalized = new StringBuilder(CharLength);
        foreach (char raw in code)
        {
            char c = char.ToUpperInvariant(raw);
            if (c is '-' or ' ') continue;
            c = c switch
            {
                'O' => '0',
                'I' or 'L' => '1',
                _ => c
            };
            if (Alphabet.IndexOf(c) < 0)
                throw new FormatException($"Carácter no válido en el código de invitación: '{raw}'.");
            normalized.Append(c);
        }

        if (normalized.Length != CharLength)
            throw new FormatException($"El código de invitación debe tener {CharLength} caracteres.");

        return normalized.ToString();
    }

    /// <summary>Forma con guiones a partir de la normalizada.</summary>
    public static string Format(string normalized) =>
        string.Join('-', Enumerable.Range(0, normalized.Length / GroupSize)
            .Select(i => normalized.Substring(i * GroupSize, GroupSize)));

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
}
