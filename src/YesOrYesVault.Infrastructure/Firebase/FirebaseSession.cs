namespace YesOrYesVault.Infrastructure.Firebase;

/// <summary>
/// Sesión activa de Firebase. Solo vive en memoria: nunca se guarda en disco,
/// así que cada vez que se abre la app hay que entrar con contraseña + huella.
/// </summary>
public sealed record FirebaseSession(
    string Uid,
    string Email,
    string IdToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt)
{
    /// <summary>Dominio del correo en minúsculas (el id de la empresa en Firestore).</summary>
    public string Domain => Email[(Email.IndexOf('@') + 1)..].ToLowerInvariant();
}

/// <summary>Lo que necesita el cliente de Firestore: un ID token vigente.</summary>
public interface IFirebaseTokenProvider
{
    Task<string> GetIdTokenAsync(CancellationToken ct = default);
}
