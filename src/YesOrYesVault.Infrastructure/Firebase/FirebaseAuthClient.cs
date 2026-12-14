using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YesOrYesVault.Infrastructure.Firebase;

/// <summary>
/// Firebase Auth por REST (Identity Toolkit + Secure Token).
///
/// Importante: la "contraseña" que recibe este cliente es el AuthKey derivado con Argon2id
/// (MasterKeyDerivation), NUNCA la contraseña maestra real.
/// </summary>
public sealed class FirebaseAuthClient : IFirebaseTokenProvider
{
    private const string IdentityBase = "https://identitytoolkit.googleapis.com/v1/";
    private const string SecureTokenUrl = "https://securetoken.googleapis.com/v1/token";
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http;
    private readonly FirebaseOptions _options;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private FirebaseSession? _session;

    public FirebaseAuthClient(HttpClient http, FirebaseOptions options)
    {
        _http = http;
        _options = options;
    }

    public FirebaseSession? CurrentSession => _session;

    public FirebaseSession RequireSession() =>
        _session ?? throw new InvalidOperationException("No hay sesión activa.");

    // ─── Registro e inicio de sesión ─────────────────────────────────────────

    public Task<FirebaseSession> SignUpAsync(string email, string authKey, CancellationToken ct = default) =>
        PasswordAuthAsync("accounts:signUp", email, authKey, ct);

    public Task<FirebaseSession> SignInAsync(string email, string authKey, CancellationToken ct = default) =>
        PasswordAuthAsync("accounts:signInWithPassword", email, authKey, ct);

    public void SignOut() => _session = null;

    private async Task<FirebaseSession> PasswordAuthAsync(
        string method, string email, string password, CancellationToken ct)
    {
        var response = await PostIdentityAsync<PasswordAuthResponse>(
            method, new { email, password, returnSecureToken = true }, ct);

        _session = new FirebaseSession(
            response.LocalId, response.Email, response.IdToken, response.RefreshToken, ExpiryFrom(response.ExpiresIn));
        return _session;
    }

    // ─── Verificación de correo ──────────────────────────────────────────────

    public async Task SendEmailVerificationAsync(CancellationToken ct = default)
    {
        string idToken = await GetIdTokenAsync(ct);
        await PostIdentityAsync<JsonElement>("accounts:sendOobCode", new { requestType = "VERIFY_EMAIL", idToken }, ct);
    }

    /// <summary>
    /// Consulta si el correo ya fue verificado. Si lo está, refresca el token para que
    /// el claim <c>email_verified</c> llegue en true a las reglas de Firestore
    /// (el token viejo lo sigue trayendo en false hasta que se renueva).
    /// </summary>
    public async Task<bool> IsEmailVerifiedAsync(CancellationToken ct = default)
    {
        string idToken = await GetIdTokenAsync(ct);
        var lookup = await PostIdentityAsync<LookupResponse>("accounts:lookup", new { idToken }, ct);
        bool verified = lookup.Users?.FirstOrDefault()?.EmailVerified ?? false;

        if (verified) await RefreshAsync(force: true, ct);
        return verified;
    }

    /// <summary>Cambia la contraseña de Firebase (nuevo AuthKey al cambiar la contraseña maestra).</summary>
    public async Task UpdatePasswordAsync(string newAuthKey, CancellationToken ct = default)
    {
        string idToken = await GetIdTokenAsync(ct);
        var response = await PostIdentityAsync<PasswordAuthResponse>(
            "accounts:update", new { idToken, password = newAuthKey, returnSecureToken = true }, ct);

        var current = RequireSession();
        _session = current with
        {
            IdToken = response.IdToken,
            RefreshToken = response.RefreshToken,
            ExpiresAt = ExpiryFrom(response.ExpiresIn)
        };
    }

    // ─── Tokens ──────────────────────────────────────────────────────────────

    /// <summary>ID token vigente; lo renueva solo si le quedan menos de 5 minutos.</summary>
    public async Task<string> GetIdTokenAsync(CancellationToken ct = default)
    {
        var session = RequireSession();
        if (session.ExpiresAt - DateTimeOffset.UtcNow > RefreshMargin) return session.IdToken;

        await RefreshAsync(force: false, ct);
        return RequireSession().IdToken;
    }

    private async Task RefreshAsync(bool force, CancellationToken ct)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            var session = RequireSession();
            if (!force && session.ExpiresAt - DateTimeOffset.UtcNow > RefreshMargin) return; // otro hilo ya lo renovó

            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = session.RefreshToken
            });
            using var response = await _http.PostAsync($"{SecureTokenUrl}?key={_options.ApiKey}", content, ct);
            var refreshed = await ReadAsync<RefreshResponse>(response, ct);

            _session = session with
            {
                IdToken = refreshed.IdToken,
                RefreshToken = refreshed.RefreshToken,
                ExpiresAt = ExpiryFrom(refreshed.ExpiresIn)
            };
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    // ─── HTTP ────────────────────────────────────────────────────────────────

    private async Task<T> PostIdentityAsync<T>(string method, object body, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync($"{IdentityBase}{method}?key={_options.ApiKey}", body, ct);
        return await ReadAsync<T>(response, ct);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            string raw = await response.Content.ReadAsStringAsync(ct);
            string message = "UNKNOWN";
            try
            {
                using var doc = JsonDocument.Parse(raw);
                message = doc.RootElement.GetProperty("error").GetProperty("message").GetString() ?? message;
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                // respuesta inesperada: nos quedamos con UNKNOWN
            }
            throw FirebaseAuthException.FromCode(message);
        }

        return await response.Content.ReadFromJsonAsync<T>(ct)
               ?? throw new FirebaseAuthException("EMPTY_RESPONSE", "Firebase devolvió una respuesta vacía.");
    }

    private static DateTimeOffset ExpiryFrom(string expiresInSeconds) =>
        DateTimeOffset.UtcNow.AddSeconds(int.TryParse(expiresInSeconds, out int s) ? s : 3600);

    // ─── DTOs ────────────────────────────────────────────────────────────────

    private sealed record PasswordAuthResponse(
        [property: JsonPropertyName("localId")] string LocalId,
        [property: JsonPropertyName("email")] string Email,
        [property: JsonPropertyName("idToken")] string IdToken,
        [property: JsonPropertyName("refreshToken")] string RefreshToken,
        [property: JsonPropertyName("expiresIn")] string ExpiresIn);

    // Secure Token usa snake_case, a diferencia de Identity Toolkit
    private sealed record RefreshResponse(
        [property: JsonPropertyName("id_token")] string IdToken,
        [property: JsonPropertyName("refresh_token")] string RefreshToken,
        [property: JsonPropertyName("expires_in")] string ExpiresIn);

    private sealed record LookupResponse(
        [property: JsonPropertyName("users")] List<LookupUser>? Users);

    private sealed record LookupUser(
        [property: JsonPropertyName("emailVerified")] bool EmailVerified);
}
