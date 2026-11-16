using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using LiquidC.Windows.Core.Models;

namespace LiquidC.Windows.Core.Services;

public sealed class FirebaseAuthRestService
{
    public const string CurrentSessionVersion = "v2_manual_auth";
    public const string DefaultProjectId = "liquidc-cuni";
    public const string DefaultApiKey = "AIzaSyDOK-AFdV2ao-YAN7IpCwNVAFrCEHfkPu0";
    public const string DefaultStorageBucket = "liquidc-cuni.firebasestorage.app";

    private readonly HttpClient _httpClient = new();
    private string? _currentIdToken;
    private DateTime _tokenExpiresAtUtc = DateTime.MinValue;

    public string? CurrentIdToken => _currentIdToken;
    public string? CurrentUid { get; private set; }
    public string? CurrentEmail { get; private set; }
    public bool IsAuthenticated => !string.IsNullOrEmpty(_currentIdToken) && !string.IsNullOrEmpty(CurrentUid);

    /// <summary>
    /// Verifica si existe una sesión activa válida de la versión v2_manual_auth.
    /// Si no existe (o pertenece a una versión anterior), devuelve false para exigir login
    /// y limpiar cualquier estado previo.
    /// </summary>
    public async Task<bool> TryRestoreSessionAsync(LocalDeviceSettings settings, LocalCacheStore cacheStore)
    {
        if (settings.SessionVersion != CurrentSessionVersion ||
            string.IsNullOrEmpty(settings.EncryptedRefreshTokenBase64))
        {
            return false;
        }

        string? refreshToken = UnprotectToken(settings.EncryptedRefreshTokenBase64);
        if (string.IsNullOrEmpty(refreshToken))
        {
            return false;
        }

        bool ok = await TryRefreshWithTokenAsync(DefaultApiKey, refreshToken, settings, cacheStore);
        if (ok)
        {
            CurrentEmail = settings.UserEmail;
        }
        return ok;
    }

    public async Task<(bool Success, string? ErrorMessage)> SignInOrCreateAsync(
        string email,
        string password,
        LocalDeviceSettings settings,
        LocalCacheStore cacheStore)
    {
        try
        {
            string cleanEmail = email.Trim();
            string url = $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={Uri.EscapeDataString(DefaultApiKey)}";
            var payload = new
            {
                email = cleanEmail,
                password,
                returnSecureToken = true
            };

            using var response = await _httpClient.PostAsJsonAsync(url, payload);
            HttpResponseMessage finalResponse = response;
            if (!response.IsSuccessStatusCode)
            {
                string signUpUrl = $"https://identitytoolkit.googleapis.com/v1/accounts:signUp?key={Uri.EscapeDataString(DefaultApiKey)}";
                finalResponse = await _httpClient.PostAsJsonAsync(signUpUrl, payload);
                if (!finalResponse.IsSuccessStatusCode)
                {
                    return (false, "Credenciales inválidas o contraseña menor a 6 caracteres.");
                }
            }

            var result = await finalResponse.Content.ReadFromJsonAsync<SignInResponse>();
            if (result is null || string.IsNullOrEmpty(result.IdToken))
            {
                return (false, "Respuesta vacía del servidor.");
            }

            _currentIdToken = result.IdToken;
            CurrentUid = result.LocalId;
            CurrentEmail = cleanEmail;
            int expiresInSeconds = int.TryParse(result.ExpiresIn, out int s) ? s : 3600;
            _tokenExpiresAtUtc = DateTime.UtcNow.AddSeconds(expiresInSeconds - 300);

            settings.SessionVersion = CurrentSessionVersion;
            settings.FirebaseProjectId = DefaultProjectId;
            settings.FirebaseApiKey = DefaultApiKey;
            settings.FirebaseStorageBucket = DefaultStorageBucket;
            settings.UserEmail = cleanEmail;
            settings.UserUid = result.LocalId;
            if (!string.IsNullOrEmpty(result.RefreshToken))
            {
                settings.EncryptedRefreshTokenBase64 = ProtectToken(result.RefreshToken);
            }

            await cacheStore.ResetAndSeedCleanSnapshotAsync();
            await cacheStore.SaveDeviceSettingsAsync(settings);

            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task SignOutAndResetAsync(LocalDeviceSettings settings, LocalCacheStore cacheStore)
    {
        _currentIdToken = null;
        CurrentUid = null;
        CurrentEmail = null;
        _tokenExpiresAtUtc = DateTime.MinValue;

        settings.SessionVersion = string.Empty;
        settings.UserUid = string.Empty;
        settings.EncryptedRefreshTokenBase64 = string.Empty;

        await cacheStore.ResetAndSeedCleanSnapshotAsync();
        await cacheStore.SaveDeviceSettingsAsync(settings);
    }

    public async Task<string?> GetValidIdTokenAsync(LocalDeviceSettings settings, LocalCacheStore cacheStore, bool forceRefresh = false)
    {
        if (!forceRefresh && !string.IsNullOrEmpty(_currentIdToken) && DateTime.UtcNow < _tokenExpiresAtUtc)
        {
            return _currentIdToken;
        }

        if (string.IsNullOrEmpty(settings.EncryptedRefreshTokenBase64))
        {
            return null;
        }

        string? refreshToken = UnprotectToken(settings.EncryptedRefreshTokenBase64);
        if (string.IsNullOrEmpty(refreshToken))
        {
            return null;
        }

        bool ok = await TryRefreshWithTokenAsync(DefaultApiKey, refreshToken, settings, cacheStore);
        return ok ? _currentIdToken : null;
    }

    private async Task<bool> TryRefreshWithTokenAsync(
        string apiKey,
        string refreshToken,
        LocalDeviceSettings settings,
        LocalCacheStore cacheStore)
    {
        try
        {
            string url = $"https://securetoken.googleapis.com/v1/token?key={Uri.EscapeDataString(apiKey)}";
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken
            });

            using var response = await _httpClient.PostAsync(url, content);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var refreshResult = await response.Content.ReadFromJsonAsync<RefreshTokenResponse>();
            if (refreshResult is null || string.IsNullOrEmpty(refreshResult.IdToken))
            {
                return false;
            }

            _currentIdToken = refreshResult.IdToken;
            CurrentUid = refreshResult.UserId;
            int expiresInSeconds = int.TryParse(refreshResult.ExpiresIn, out int s) ? s : 3600;
            _tokenExpiresAtUtc = DateTime.UtcNow.AddSeconds(expiresInSeconds - 300);

            if (!string.IsNullOrEmpty(refreshResult.RefreshToken) && refreshResult.RefreshToken != refreshToken)
            {
                settings.EncryptedRefreshTokenBase64 = ProtectToken(refreshResult.RefreshToken);
                await cacheStore.SaveDeviceSettingsAsync(settings);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string ProtectToken(string plainText)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(plainText);
        byte[] encrypted = ProtectedData.Protect(bytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encrypted);
    }

    private static string? UnprotectToken(string encryptedBase64)
    {
        try
        {
            byte[] encrypted = Convert.FromBase64String(encryptedBase64);
            byte[] decrypted = ProtectedData.Unprotect(encrypted, optionalEntropy: null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(decrypted);
        }
        catch
        {
            return null;
        }
    }

    private sealed class SignInResponse
    {
        [JsonPropertyName("idToken")]
        public string IdToken { get; set; } = string.Empty;

        [JsonPropertyName("refreshToken")]
        public string RefreshToken { get; set; } = string.Empty;

        [JsonPropertyName("expiresIn")]
        public string ExpiresIn { get; set; } = "3600";

        [JsonPropertyName("localId")]
        public string LocalId { get; set; } = string.Empty;
    }

    private sealed class RefreshTokenResponse
    {
        [JsonPropertyName("id_token")]
        public string IdToken { get; set; } = string.Empty;

        [JsonPropertyName("refresh_token")]
        public string RefreshToken { get; set; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public string ExpiresIn { get; set; } = "3600";

        [JsonPropertyName("user_id")]
        public string UserId { get; set; } = string.Empty;
    }
}
