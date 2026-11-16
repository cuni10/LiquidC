using System.Net.Http.Headers;
using System.Text.Json;
using LiquidC.Windows.Core.Models;

namespace LiquidC.Windows.Core.Services;

/// <summary>
/// Cliente para subir archivos adjuntos (PDFs de rutinas o imágenes de apuntes)
/// a Firebase Storage (capa gratuita 5 GB) autenticando con el Firebase ID Token del usuario.
/// </summary>
public sealed class FirebaseStorageRestService
{
    private readonly HttpClient _httpClient = new();

    public async Task<(AttachmentItem? Attachment, string? ErrorMessage)> UploadAttachmentAsync(
        string storageBucket,
        string uid,
        string idToken,
        string activityId,
        string localFilePath)
    {
        try
        {
            if (!File.Exists(localFilePath))
            {
                return (null, "El archivo local no existe.");
            }

            string fileName = Path.GetFileName(localFilePath);
            string ext = Path.GetExtension(fileName).ToLowerInvariant();
            string contentType = ext switch
            {
                ".pdf" => "application/pdf",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                _ => "application/octet-stream"
            };
            string attachmentType = ext == ".pdf" ? "pdf" : "image";

            string objectPath = $"users/{uid}/attachments/{activityId}/{fileName}";
            string encodedObjectPath = Uri.EscapeDataString(objectPath);
            string url = $"https://firebasestorage.googleapis.com/v0/b/{Uri.EscapeDataString(storageBucket)}/o?uploadType=media&name={encodedObjectPath}";

            byte[] fileBytes = await File.ReadAllBytesAsync(localFilePath);
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", idToken);
            request.Content = new ByteArrayContent(fileBytes);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

            using var response = await _httpClient.SendAsync(request);
            string responseBody = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                return (null, $"Error al subir a Firebase Storage: {responseBody}");
            }

            using var doc = JsonDocument.Parse(responseBody);
            string downloadToken = doc.RootElement.TryGetProperty("downloadTokens", out var tokProp)
                ? tokProp.GetString() ?? ""
                : "";

            string downloadUrl = string.IsNullOrEmpty(downloadToken)
                ? $"https://firebasestorage.googleapis.com/v0/b/{Uri.EscapeDataString(storageBucket)}/o/{encodedObjectPath}?alt=media"
                : $"https://firebasestorage.googleapis.com/v0/b/{Uri.EscapeDataString(storageBucket)}/o/{encodedObjectPath}?alt=media&token={Uri.EscapeDataString(downloadToken)}";

            return (new AttachmentItem
            {
                Name = fileName,
                Url = downloadUrl,
                Type = attachmentType
            }, null);
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }
}
