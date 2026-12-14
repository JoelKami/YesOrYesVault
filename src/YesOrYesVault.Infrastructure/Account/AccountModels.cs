using YesOrYesVault.Core.Crypto;

namespace YesOrYesVault.Infrastructure.Account;

/// <summary>Error de flujo con un mensaje listo para mostrar al usuario.</summary>
public sealed class AccountException(string message) : Exception(message);

/// <summary>
/// Estado intermedio entre "Firebase ya me autenticó" y "ya tengo mi llave privada":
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

/// <summary>Sesión desbloqueada: la llave privada RSA está en memoria. Dispose = borrarla.</summary>
public sealed class VaultSession : IDisposable
{
    internal VaultSession(string uid, string email, string domain, string nombreCompleto, string rol, UserKeyPair keys)
    {
        Uid = uid;
        Email = email;
        Domain = domain;
        NombreCompleto = nombreCompleto;
        Rol = rol;
        Keys = keys;
    }

    public string Uid { get; }
    public string Email { get; }
    public string Domain { get; }
    public string NombreCompleto { get; }
    public string Rol { get; }
    public bool IsAdmin => Rol == "ADMIN";

    internal UserKeyPair Keys { get; }

    public void Dispose() => Keys.Dispose();
}

public enum LoginStatus
{
    /// <summary>Todo bien: hay <see cref="LoginResult.Session"/>.</summary>
    Unlocked,

    /// <summary>Falta dar clic al enlace del correo.</summary>
    EmailNotVerified,

    /// <summary>La cuenta existe pero nunca se generaron llaves/perfil (registro a medias).</summary>
    RegistrationIncomplete,

    /// <summary>Este equipo no está registrado (o fue revocado): hace falta el código de recuperación.</summary>
    DeviceNotRegistered,

    /// <summary>Cuenta creada, pero el admin aún no la activa.</summary>
    PendingApproval
}

public sealed record LoginResult(LoginStatus Status, VaultSession? Session = null, AccountContext? Context = null);
