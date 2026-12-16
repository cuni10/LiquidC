using System.Text.Json.Serialization;

namespace LiquidC.Windows.Core.Models;

public sealed class UserConfig
{
    [JsonPropertyName("firstUseDate")]
    public string FirstUseDate { get; set; } = "2026-11-15";

    [JsonPropertyName("dayRolloverHour")]
    public int DayRolloverHour { get; set; } = 4;

    [JsonPropertyName("sidebarCategoryIds")]
    public List<string>? SidebarCategoryIds { get; set; }

    [JsonPropertyName("logsRev")]
    public string LogsRev { get; set; } = string.Empty;

    [JsonPropertyName("categoriesRev")]
    public string CategoriesRev { get; set; } = string.Empty;

    [JsonPropertyName("activitiesRev")]
    public string ActivitiesRev { get; set; } = string.Empty;

    [JsonPropertyName("configRev")]
    public string ConfigRev { get; set; } = string.Empty;

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = DateTime.UtcNow.ToString("O");
}

public sealed class CategoryItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("icon")]
    public string Icon { get; set; } = string.Empty;

    [JsonPropertyName("order")]
    public int Order { get; set; }

    [JsonPropertyName("isArchived")]
    public bool IsArchived { get; set; }

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");
}

public sealed class AttachmentItem
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = "pdf";

    [JsonIgnore]
    public Uri? SafeUri => Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u : null;
}

public sealed class ActivityItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("categoryId")]
    public string CategoryId { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("order")]
    public int Order { get; set; }

    [JsonPropertyName("hasDetail")]
    public bool HasDetail { get; set; }

    [JsonPropertyName("markdownContent")]
    public string MarkdownContent { get; set; } = string.Empty;

    [JsonPropertyName("attachments")]
    public List<AttachmentItem> Attachments { get; set; } = [];

    [JsonPropertyName("isArchived")]
    public bool IsArchived { get; set; }

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    [JsonPropertyName("archivedAt")]
    public string? ArchivedAt { get; set; }
}

public sealed class MonthlyActivityLog
{
    [JsonPropertyName("yearMonth")]
    public string YearMonth { get; set; } = string.Empty;

    [JsonPropertyName("days")]
    public Dictionary<string, List<string>> Days { get; set; } = [];

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = DateTime.UtcNow.ToString("O");
}

public sealed class LocalCacheSnapshot
{
    [JsonPropertyName("config")]
    public UserConfig Config { get; set; } = new();

    [JsonPropertyName("categories")]
    public List<CategoryItem> Categories { get; set; } = [];

    [JsonPropertyName("activities")]
    public List<ActivityItem> Activities { get; set; } = [];

    [JsonPropertyName("monthlyLogs")]
    public Dictionary<string, MonthlyActivityLog> MonthlyLogs { get; set; } = [];

    [JsonPropertyName("syncedLogsRev")]
    public string SyncedLogsRev { get; set; } = string.Empty;

    [JsonPropertyName("syncedCategoriesRev")]
    public string SyncedCategoriesRev { get; set; } = string.Empty;

    [JsonPropertyName("syncedActivitiesRev")]
    public string SyncedActivitiesRev { get; set; } = string.Empty;

    [JsonPropertyName("syncedConfigRev")]
    public string SyncedConfigRev { get; set; } = string.Empty;
}

public enum MutationType
{
    ToggleDayActivity,
    UpsertActivity,
    UpsertCategory,
    UpdateConfig,
    DeleteActivity,
    DeleteCategory,
    ReplaceMonthLog
}

public sealed class OfflineMutation
{
    [JsonPropertyName("mutationId")]
    public string MutationId { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("type")]
    public MutationType Type { get; set; }

    [JsonPropertyName("yearMonth")]
    public string? YearMonth { get; set; }

    [JsonPropertyName("dayKey")]
    public string? DayKey { get; set; }

    [JsonPropertyName("activityId")]
    public string? ActivityId { get; set; }

    [JsonPropertyName("isCompleted")]
    public bool IsCompleted { get; set; }

    [JsonPropertyName("activityPayload")]
    public ActivityItem? ActivityPayload { get; set; }

    [JsonPropertyName("categoryPayload")]
    public CategoryItem? CategoryPayload { get; set; }

    [JsonPropertyName("configPayload")]
    public UserConfig? ConfigPayload { get; set; }

    [JsonPropertyName("categoryId")]
    public string? CategoryId { get; set; }

    [JsonPropertyName("monthLogPayload")]
    public MonthlyActivityLog? MonthLogPayload { get; set; }

    [JsonPropertyName("createdAtUtc")]
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class PendingToggleEntry
{
    [JsonPropertyName("yearMonth")]
    public string YearMonth { get; set; } = string.Empty;

    [JsonPropertyName("dayKey")]
    public string DayKey { get; set; } = string.Empty;

    [JsonPropertyName("activityId")]
    public string ActivityId { get; set; } = string.Empty;

    [JsonPropertyName("isCompleted")]
    public bool IsCompleted { get; set; }

    [JsonPropertyName("epoch")]
    public long Epoch { get; set; }
}

public sealed class LocalDeviceSettings
{
    [JsonPropertyName("sessionVersion")]
    public string SessionVersion { get; set; } = string.Empty;

    [JsonPropertyName("firebaseProjectId")]
    public string FirebaseProjectId { get; set; } = "liquidc-cuni";

    [JsonPropertyName("firebaseApiKey")]
    public string FirebaseApiKey { get; set; } = "AIzaSyDOK-AFdV2ao-YAN7IpCwNVAFrCEHfkPu0";

    [JsonPropertyName("firebaseStorageBucket")]
    public string FirebaseStorageBucket { get; set; } = "liquidc-cuni.firebasestorage.app";

    [JsonPropertyName("userEmail")]
    public string UserEmail { get; set; } = string.Empty;

    [JsonPropertyName("userUid")]
    public string UserUid { get; set; } = string.Empty;

    [JsonPropertyName("encryptedRefreshTokenBase64")]
    public string EncryptedRefreshTokenBase64 { get; set; } = string.Empty;

    [JsonPropertyName("localWallpaperPath")]
    public string LocalWallpaperPath { get; set; } = string.Empty;

    [JsonPropertyName("wallpaperDimming")]
    public double WallpaperDimming { get; set; } = 0.78;

    [JsonPropertyName("wallpaperBlur")]
    public double WallpaperBlur { get; set; } = 0.78;

    /// <summary>
    /// Lista de IDs de categorías visibles en el menú lateral. Null = mostrar todas las activas por defecto.
    /// </summary>
    [JsonPropertyName("sidebarCategoryIds")]
    public List<string>? SidebarCategoryIds { get; set; }
}
