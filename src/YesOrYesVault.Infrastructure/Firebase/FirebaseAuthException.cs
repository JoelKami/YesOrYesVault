namespace YesOrYesVault.Infrastructure.Firebase;

/// <summary>Error devuelto por Firebase Auth, con el código original y un mensaje en español.</summary>
public sealed class FirebaseAuthException(string code, string message) : Exception(message)
{
    /// <summary>Código de Firebase, por ejemplo <c>EMAIL_EXISTS</c> o <c>INVALID_LOGIN_CREDENTIALS</c>.</summary>
    public string Code { get; } = code;

    internal static FirebaseAuthException FromCode(string rawMessage)
    {
        // Firebase a veces manda "WEAK_PASSWORD : Password should be at least 6 characters"
        string code = rawMessage.Split(" : ", 2)[0].Trim();

        string message = code switch
        {
            "EMAIL_EXISTS" => "Ya existe una cuenta con ese correo.",
            "INVALID_LOGIN_CREDENTIALS" or "EMAIL_NOT_FOUND" or "INVALID_PASSWORD"
                => "Correo o contraseña incorrectos.",
            "USER_DISABLED" => "Esta cuenta fue deshabilitada.",
            "TOO_MANY_ATTEMPTS_TRY_LATER" => "Demasiados intentos. Espera unos minutos e inténtalo de nuevo.",
            "INVALID_EMAIL" => "El correo no es válido.",
            "TOKEN_EXPIRED" or "INVALID_REFRESH_TOKEN" or "INVALID_ID_TOKEN" or "USER_NOT_FOUND"
                => "Tu sesión expiró. Vuelve a iniciar sesión.",
            "OPERATION_NOT_ALLOWED" => "El inicio de sesión con correo no está habilitado en Firebase.",
            "API_KEY_INVALID" or "API_KEY_SERVICE_BLOCKED"
                => "La API key de Firebase no es válida o no tiene permiso para este servicio.",
            _ => $"Error de autenticación ({code})."
        };

        return new FirebaseAuthException(code, message);
    }
}
