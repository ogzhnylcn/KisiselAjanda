namespace KisiselAjanda.Services;

public record SyncResult(
    bool Success,
    string StatusMessage,
    DateTime? SyncedAt = null,
    bool CloudBackupFound = false,
    int CloudMediaCount = 0);

public interface ISyncService
{
    bool IsConnected { get; }
    string StatusText { get; }
    Task<SyncResult> ConnectAsync(string clientId, string clientSecret, CancellationToken ct = default);
    void Disconnect();
    Task<SyncResult> SyncNowAsync(CancellationToken ct = default);
    Task<SyncResult> RestoreFromCloudAsync(CancellationToken ct = default);
}
