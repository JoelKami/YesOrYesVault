namespace YesOrYesVault.Infrastructure.Account;

/// <summary>Rutas del modelo de datos (ver firestore.rules).</summary>
internal static class FirestorePaths
{
    public static string Empresa(string dominio) => $"empresas/{dominio}";

    public static string Usuarios(string dominio) => $"empresas/{dominio}/usuarios";

    public static string Usuario(string dominio, string uid) => $"empresas/{dominio}/usuarios/{uid}";

    public static string Dispositivo(string dominio, string uid, string deviceId) =>
        $"{Usuario(dominio, uid)}/dispositivos/{deviceId}";

    public static string Recuperacion(string dominio, string uid) => $"{Usuario(dominio, uid)}/privado/recuperacion";

    public static string BovedaPersonal(string dominio, string uid) => $"empresas/{dominio}/bovedas_personales/{uid}";

    public static string BovedaCompartida(string dominio, string vaultId) =>
        $"empresas/{dominio}/bovedas_compartidas/{vaultId}";
}
