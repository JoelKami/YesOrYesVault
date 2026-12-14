namespace YesOrYesVault.Infrastructure.Firebase;

/// <summary>
/// Configuración pública del proyecto de Firebase.
///
/// La ApiKey NO es un secreto: viaja dentro de cualquier app que use Firebase.
/// Lo que protege los datos son las reglas de Firestore y la restricción de la key
/// en Google Cloud (solo Identity Toolkit, Token Service y Cloud Firestore).
/// </summary>
public sealed record FirebaseOptions(string ApiKey, string ProjectId)
{
    public static FirebaseOptions Default { get; } = new(
        ApiKey: "AIzaSyDbua4CuNoFjyZVUpf4Gy5V1gQS-pG90ok",
        ProjectId: "yesoryesvault");
}
