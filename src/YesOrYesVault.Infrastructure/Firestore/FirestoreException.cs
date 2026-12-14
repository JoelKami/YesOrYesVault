using System.Net;

namespace YesOrYesVault.Infrastructure.Firestore;

/// <summary>Error de la API de Firestore (por ejemplo PERMISSION_DENIED cuando las reglas lo bloquean).</summary>
public sealed class FirestoreException(HttpStatusCode statusCode, string status, string message)
    : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;

    /// <summary>Estado de Google, por ejemplo <c>PERMISSION_DENIED</c>, <c>NOT_FOUND</c>, <c>FAILED_PRECONDITION</c>.</summary>
    public string Status { get; } = status;

    public bool IsPermissionDenied => Status == "PERMISSION_DENIED";

    /// <summary>Falló una precondición (p. ej. crear un documento que ya existía).</summary>
    public bool IsPreconditionFailed => Status is "FAILED_PRECONDITION" or "ALREADY_EXISTS" or "NOT_FOUND";
}
