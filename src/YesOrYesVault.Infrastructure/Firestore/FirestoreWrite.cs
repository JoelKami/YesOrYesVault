namespace YesOrYesVault.Infrastructure.Firestore;

/// <summary>Una operación dentro de un commit (equivale a cada paso de un <c>batch()</c> en Android).</summary>
public abstract record FirestoreWrite
{
    /// <summary>
    /// Escribe campos en un documento.
    /// <list type="bullet">
    /// <item>Sin <see cref="UpdateMask"/>: reemplaza el documento completo (como <c>.set()</c>).</item>
    /// <item>Con <see cref="UpdateMask"/>: solo toca esos campos (como <c>.update()</c> o <c>SetOptions.merge()</c>).</item>
    /// </list>
    /// </summary>
    public sealed record Set(string DocumentPath, IReadOnlyDictionary<string, object?> Fields) : FirestoreWrite
    {
        /// <summary>Rutas de campo a modificar. Usa <see cref="FieldPath.Of"/> para armarlas.</summary>
        public IReadOnlyList<string>? UpdateMask { get; init; }

        /// <summary>Precondición: true = debe existir; false = no debe existir (crear sin pisar); null = da igual.</summary>
        public bool? MustExist { get; init; }

        /// <summary>Equivale a <c>FieldValue.arrayUnion</c>: agrega elementos si no están.</summary>
        public IReadOnlyList<ArrayUnion>? ArrayUnions { get; init; }

        /// <summary>Equivale a <c>FieldValue.arrayRemove</c>.</summary>
        public IReadOnlyList<ArrayRemove>? ArrayRemoves { get; init; }
    }

    public sealed record Delete(string DocumentPath) : FirestoreWrite;
}

public sealed record ArrayUnion(string FieldPath, IReadOnlyList<object?> Elements);

public sealed record ArrayRemove(string FieldPath, IReadOnlyList<object?> Elements);

/// <summary>
/// Arma rutas de campo para updateMask y transforms.
/// Ejemplo: <c>FieldPath.Of("sobres_digitales", uid)</c> → <c>sobres_digitales.`3fA9...`</c>.
/// Los segmentos que no son identificadores simples (p. ej. uids que empiezan con número) van entre backticks.
/// </summary>
public static class FieldPath
{
    public static string Of(params string[] segments) => string.Join('.', segments.Select(Quote));

    private static string Quote(string segment)
    {
        bool simple = segment.Length > 0
                      && (char.IsAsciiLetter(segment[0]) || segment[0] == '_')
                      && segment.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

        return simple ? segment : $"`{segment.Replace("\\", "\\\\").Replace("`", "\\`")}`";
    }
}
