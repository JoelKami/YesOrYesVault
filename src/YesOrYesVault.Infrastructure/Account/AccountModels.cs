using YesOrYesVault.Core.Crypto;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>Error de flujo con un mensaje listo para mostrar al usuario.</summary>
public sealed class AccountException(string message) : Exception(message);

/// <summary>
/// Estado intermedio entre "Firebase ya autenticó" y "la llave privada ya está abierta":
/// guarda las claves derivadas de la contraseña para no pedirla otra vez
/// (verificar correo, registrar equipo con código de recuperación...).
/// </summary>
public sealed class AccountContext : IDisposable
{
    internal AccountContext(string email, MasterKeys master)
    {
        Email = email;
        Master = master;
    }

    public string Email { get; }
    internal MasterKeys Master { get; }

    public void Dispose() => Master.Dispose();
}

/// <summary>
/// Sesión desbloqueada: la llave privada RSA está en memoria. Dispose = borrarla.
/// La sesión es del usuario, no de una organización: las orgs se eligen después.
/// </summary>
public sealed class VaultSession : IDisposable
{
    internal VaultSession(string uid, string email, string nombreCompleto, UserKeyPair keys)
    {
        Uid = uid;
        Email = email;
        NombreCompleto = nombreCompleto;
        Keys = keys;
    }

    public string Uid { get; }
    public string Email { get; }
    /// <summary>Se actualiza al cambiar el nombre desde el perfil (ver ProfileService).</summary>
    public string NombreCompleto { get; internal set; }

    internal UserKeyPair Keys { get; }

    public void Dispose() => Keys.Dispose();
}

public enum LoginStatus
{
    /// <summary>Todo bien: hay <see cref="LoginResult.Session"/>.</summary>
    Unlocked,

    /// <summary>Falta abrir el enlace del correo.</summary>
    EmailNotVerified,

    /// <summary>La cuenta existe pero nunca se generaron llaves/perfil (registro a medias).</summary>
    RegistrationIncomplete,

    /// <summary>Este equipo no está registrado (o fue revocado): hace falta el código de recuperación.</summary>
    DeviceNotRegistered
}

public sealed record LoginResult(LoginStatus Status, VaultSession? Session = null, AccountContext? Context = null);
