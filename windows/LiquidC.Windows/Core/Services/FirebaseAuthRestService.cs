using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using LiquidC.Windows.Core.Models;

namespace LiquidC.Windows.Core.Services;

/// <summary>
/// Cliente de autenticación contra Firebase Auth REST API para Windows 11.
/// Evita empaquetar claves privadas de Service Account dentro del .exe y resguarda
/// el Refresh Token cifrado con Windows DPAPI (CurrentUser).
/// </summary>
public sealed class FirebaseAuthRestService
{
    private readonly HttpClient _httpClient = new();
    private string? _currentIdToken;
    private DateTime _tokenExpiresAtUtc = DateTime.MinValue;

    public string? CurrentIdToken => _currentIdToken;
    public string? CurrentUid { get; private set; }
    public bool IsAuthenticated => !string.IsNullOrEmpty(_currentIdToken) && !string.IsNullOrEmpty(CurrentUid);

    public async Task<(bool Success, string? ErrorMessage)> SignInWithEmailPasswordAsync(
        string apiKey,
        string email,
        string password,
        LocalDeviceSettings settings,
        LocalCacheStore cacheStore)
    {
        try
        {
            string url = $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={Uri.EscapeDataString(apiKey)}";
            var payload = new
            {
                email,
                password,
                returnSecureToken = true
            };

            using var response = await _httpClient.PostAsJsonAsync(url, payload);
            HttpResponseMessage finalResponse = response;
            if (!response.IsSuccessStatusCode)
            {
                // Si es la primera vez que inicia sesión, crear el usuario automáticamente con signUp
                string signUpUrl = $"https://identitytoolkit.googleapis.com/v1/accounts:signUp?key={Uri.EscapeDataString(apiKey)}";
                finalResponse = await _httpClient.PostAsJsonAsync(signUpUrl, payload);
                if (!finalResponse.IsSuccessStatusCode)
                {
                    string errorBody = await finalResponse.Content.ReadAsStringAsync();
                    return (false, $"Firebase Auth rechazó las credenciales: {errorBody}");
                }
            }

            var result = await finalResponse.Content.ReadFromJsonAsync<SignInResponse>();
            if (result is null || string.IsNullOrEmpty(result.IdToken) || string.IsNullOrEmpty(result.RefreshToken))
            {
                return (false, "Respuesta de Firebase Auth incompleta.");
            }

            _currentIdToken = result.IdToken;
            CurrentUid = result.LocalId;
            int expiresInSeconds = int.TryParse(result.ExpiresIn, out int s) ? s : 3600;
            _tokenExpiresAtUtc = DateTime.UtcNow.AddSeconds(expiresInSeconds - 300);

            settings.UserEmail = email;
            settings.UserUid = result.LocalId;
            settings.EncryptedRefreshTokenBase64 = ProtectToken(result.RefreshToken);
            await cacheStore.SaveDeviceSettingsAsync(settings);

            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<string?> GetValidIdTokenAsync(LocalDeviceSettings settings, LocalCacheStore cacheStore, bool forceRefresh = false)
    {
        if (!forceRefresh && !string.IsNullOrEmpty(_currentIdToken) && DateTime.UtcNow < _tokenExpiresAtUtc)
        {
            return _currentIdToken;
        }

        if (string.IsNullOrEmpty(settings.FirebaseApiKey) || string.IsNullOrEmpty(settings.EncryptedRefreshTokenBase64))
        {
            return null;
        }

        string? refreshToken = UnprotectToken(settings.EncryptedRefreshTokenBase64);
        if (string.IsNullOrEmpty(refreshToken))
        {
            return null;
        }

        try
        {
            string url = $"https://securetoken.googleapis.com/v1/token?key={Uri.EscapeDataString(settings.FirebaseApiKey)}";
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken
            });

            using var response = await _httpClient.PostAsync(url, content);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var refreshResult = await response.Content.ReadFromJsonAsync<RefreshTokenResponse>();
            if (refreshResult is null || string.IsNullOrEmpty(refreshResult.IdToken))
            {
                return null;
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

            return _currentIdToken;
        }
        catch
        {
            return null;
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
