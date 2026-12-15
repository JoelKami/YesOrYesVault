namespace YesOrYesVault.Infrastructure.Account;

/// <summary>
/// Rutas del modelo de datos (ver firestore.rules).
///
///   usuarios/{uid}                         perfil global (email, nombre, public_key)
///     dispositivos/{deviceId}              copia cifrada de la llave privada por equipo
///     privado/recuperacion                 copia cifrada con el código de recuperación
///     membresias/{orgId}                   índice de organizaciones del usuario
///   bovedas_personales/{uid}               bóveda personal (independiente de las orgs)
///   orgs/{orgId}                           nombre, creado_por
///     miembros/{uid}                       rol, activo, public_key (copia), …
///     concesiones/{vaultId}_{uid}          acceso prometido, pendiente de sellar
///     bovedas_compartidas/{vaultId}        bóvedas de la organización
///   invitaciones/{código}                  invitación (en la raíz: el código dice a qué org pertenece)
/// </summary>
internal static class FirestorePaths
{
    // ─── Usuario ─────────────────────────────────────────────────────────────

    public static string Usuario(string uid) => $"usuarios/{uid}";

    public static string Dispositivo(string uid, string deviceId) => $"{Usuario(uid)}/dispositivos/{deviceId}";

    public static string Recuperacion(string uid) => $"{Usuario(uid)}/privado/recuperacion";

    public static string Membresias(string uid) => $"{Usuario(uid)}/membresias";

    public static string Membresia(string uid, string orgId) => $"{Membresias(uid)}/{orgId}";

    public static string BovedaPersonal(string uid) => $"bovedas_personales/{uid}";

    // ─── Organización ────────────────────────────────────────────────────────

    public static string Org(string orgId) => $"orgs/{orgId}";

    public static string Miembros(string orgId) => $"{Org(orgId)}/miembros";

    public static string Miembro(string orgId, string uid) => $"{Miembros(orgId)}/{uid}";

    public static string Concesiones(string orgId) => $"{Org(orgId)}/concesiones";

    public static string Concesion(string orgId, string vaultId, string uid) => $"{Concesiones(orgId)}/{vaultId}_{uid}";

    public const string BovedasCompartidasCollection = "bovedas_compartidas";

    public static string BovedaCompartida(string orgId, string vaultId) =>
        $"{Org(orgId)}/{BovedasCompartidasCollection}/{vaultId}";

    // ─── Invitaciones ────────────────────────────────────────────────────────

    public const string InvitacionesCollection = "invitaciones";

    public static string Invitacion(string normalizedCode) => $"{InvitacionesCollection}/{normalizedCode}";
}
