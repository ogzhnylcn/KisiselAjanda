using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KisiselAjanda.Data;
using KisiselAjanda.Models;

namespace KisiselAjanda.Services;

/// <summary>
/// Offline-first Google Drive API v3 (appDataFolder) sync using OAuth 2.0 PKCE loopback (TcpListener).
/// Stores encrypted OAuth tokens locally via Windows DPAPI.
/// </summary>
public class GoogleDriveSyncService : ISyncService
{
    private const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string DriveFilesEndpoint = "https://www.googleapis.com/drive/v3/files";
    private const string DriveUploadEndpoint = "https://www.googleapis.com/upload/drive/v3/files";
    private const string Scope = "https://www.googleapis.com/auth/drive.appdata https://www.googleapis.com/auth/userinfo.email";

    private readonly AppPaths _paths;
    private readonly BackupService _backupService;
    private readonly SettingsStore _settingsStore;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private OAuthTokenData? _token;
    private string _statusText = "Google Drive Bağlı Değil";

    public bool IsConnected => _token != null && !string.IsNullOrWhiteSpace(_token.RefreshToken);
    public string StatusText => _statusText;
    public event Action<string>? SyncStatusChanged;

    public GoogleDriveSyncService(AppPaths paths, BackupService backupService, SettingsStore settingsStore)
    {
        _paths = paths;
        _backupService = backupService;
        _settingsStore = settingsStore;
        LoadToken();
        if (IsConnected)
            UpdateStatus("Google Drive Güncel");
    }

    private void UpdateStatus(string text)
    {
        _statusText = text;
        SyncStatusChanged?.Invoke(text);
    }

    public async Task<SyncResult> ConnectAsync(string clientId, string clientSecret, CancellationToken ct = default)
    {
        var effectiveClientId = (string.IsNullOrWhiteSpace(clientId) ? GoogleOAuthConfig.ClientId : clientId)
            .Trim().Trim('\uFEFF');
        var effectiveSecret = (string.IsNullOrWhiteSpace(clientSecret) ? GoogleOAuthConfig.ClientSecret : clientSecret)
            .Trim().Trim('\uFEFF');

        if (string.IsNullOrWhiteSpace(effectiveClientId))
            return new SyncResult(false, "Google OAuth uygulama kimliği yapılandırılmamış.");

        var verifier = GenerateCodeVerifier();
        var challenge = GenerateCodeChallenge(verifier);
        var state = Guid.NewGuid().ToString("N");

        // Zero-admin TcpListener on 127.0.0.1 ephemeral port
        using var tcpListener = new TcpListener(IPAddress.Loopback, 0);
        tcpListener.Start();
        var port = ((IPEndPoint)tcpListener.LocalEndpoint).Port;
        var redirectUri = $"http://127.0.0.1:{port}/callback";

        var authUrl = $"{AuthEndpoint}?client_id={Uri.EscapeDataString(effectiveClientId)}" +
                      $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                      $"&response_type=code" +
                      $"&scope={Uri.EscapeDataString(Scope)}" +
                      $"&access_type=offline&prompt=consent" +
                      $"&code_challenge={Uri.EscapeDataString(challenge)}&code_challenge_method=S256" +
                      $"&state={state}";

        UpdateStatus("Tarayıcıda Google girişi bekleniyor...");
        Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

        Dictionary<string, string> queryParams;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMinutes(3));
            queryParams = await WaitForOAuthCallbackAsync(tcpListener, timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            UpdateStatus("Google girişi zaman aşımına uğradı");
            return new SyncResult(false, "Google girişi tamamlanmadan zaman aşımına uğradı.");
        }
        catch (Exception ex)
        {
            UpdateStatus("Google bağlantı hatası");
            return new SyncResult(false, $"Bağlantı dinleme hatası: {ex.Message}");
        }
        finally
        {
            tcpListener.Stop();
        }

        queryParams.TryGetValue("code", out var code);
        queryParams.TryGetValue("state", out var returnedState);
        queryParams.TryGetValue("error", out var error);

        if (!string.IsNullOrEmpty(error) || string.IsNullOrWhiteSpace(code) || returnedState != state)
        {
            UpdateStatus("Google Drive Bağlı Değil");
            return new SyncResult(false, $"Google yetkilendirmesi iptal edildi veya başarısız: {error ?? "geçersiz yanıt"}");
        }

        // Exchange authorization code for tokens
        var form = new Dictionary<string, string>
        {
            ["code"] = code,
            ["client_id"] = effectiveClientId,
            ["redirect_uri"] = redirectUri,
            ["grant_type"] = "authorization_code",
            ["code_verifier"] = verifier
        };
        if (!string.IsNullOrWhiteSpace(effectiveSecret))
            form["client_secret"] = effectiveSecret;

        var resp = await _http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), ct);
        var json = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            UpdateStatus("Google Token Hatası");
            return new SyncResult(false, $"Google oturum anahtarı alınamadı ({(int)resp.StatusCode}).");
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        _token = new OAuthTokenData
        {
            AccessToken = root.GetProperty("access_token").GetString() ?? "",
            RefreshToken = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString() ?? "" : "",
            ExpiresAtUtc = DateTime.UtcNow.AddSeconds(root.TryGetProperty("expires_in", out var ei) ? ei.GetInt32() - 60 : 3000),
            ClientId = effectiveClientId,
            ClientSecret = effectiveSecret
        };

        var email = await FetchUserEmailAsync(_token.AccessToken, ct);
        SaveToken();

        var settings = _settingsStore.Load();
        settings.GoogleAccountEmail = email ?? "Bağlı Google Hesabı";
        settings.GoogleDriveEnabled = true;
        _settingsStore.Save(settings);

        // Safety check: does a cloud backup ALREADY exist in appDataFolder?
        // If yes, DO NOT overwrite it blindly (protects fresh installs / formatted PCs!).
        try
        {
            var existingRemote = await ListAppDataFilesAsync(_token.AccessToken, ct);
            if (existingRemote.ContainsKey("ajanda.db"))
            {
                var cloudMediaCount = existingRemote.Keys.Count(k => k.StartsWith("media_", StringComparison.OrdinalIgnoreCase));
                UpdateStatus("Google Drive Bağlı (Yedek Bulundu)");
                return new SyncResult(
                    true,
                    $"Bağlandı ({settings.GoogleAccountEmail}) — Bulutta mevcut yedek bulundu ({cloudMediaCount} görsel/PDF).",
                    DateTime.Now,
                    CloudBackupFound: true,
                    CloudMediaCount: cloudMediaCount);
            }
        }
        catch { }

        // No cloud backup yet -> run first backup sync automatically
        var initialSync = await SyncNowAsync(ct);
        if (initialSync.Success)
        {
            return new SyncResult(true, $"Bağlandı ({settings.GoogleAccountEmail}) ve ilk yedek alındı ✓", initialSync.SyncedAt);
        }

        UpdateStatus("Google Drive Bağlı");
        return new SyncResult(true, $"Bağlandı ({settings.GoogleAccountEmail}) — {initialSync.StatusMessage}", DateTime.Now);
    }

    public void Disconnect()
    {
        _token = null;
        try
        {
            if (File.Exists(_paths.DriveTokenPath))
                File.Delete(_paths.DriveTokenPath);
        }
        catch { }

        var settings = _settingsStore.Load();
        settings.GoogleDriveEnabled = false;
        settings.GoogleAccountEmail = string.Empty;
        _settingsStore.Save(settings);
        UpdateStatus("Google Drive Bağlı Değil");
    }

    public async Task<SyncResult> SyncNowAsync(CancellationToken ct = default)
    {
        if (!IsConnected)
            return new SyncResult(false, "Google Drive bağlı değil.");

        try
        {
            UpdateStatus("Google Drive Senkronize Ediliyor...");
            var accessToken = await EnsureValidAccessTokenAsync(ct);
            if (string.IsNullOrEmpty(accessToken))
            {
                UpdateStatus("Google Drive Oturum Yenileme Gerekli");
                return new SyncResult(false, "Oturum yenilenemedi. Lütfen tekrar bağlanın.");
            }

            var existingRemote = await ListAppDataFilesAsync(accessToken, ct);

            // 1. Create consistent SQLite snapshot and upload to appDataFolder
            var snapshotPath = _backupService.CreateBackup("drive_sync_tmp");
            try
            {
                await UpsertAppDataFileAsync(accessToken, existingRemote, "ajanda.db", snapshotPath, "application/x-sqlite3", ct);
            }
            finally
            {
                try { File.Delete(snapshotPath); } catch { }
            }

            // 2. Upload settings.json
            if (File.Exists(_paths.SettingsPath))
            {
                await UpsertAppDataFileAsync(accessToken, existingRemote, "settings.json", _paths.SettingsPath, "application/json", ct);
            }

            // 3. Upload any missing Media/ files (images AND PDFs)
            int uploadedMedia = 0;
            int totalLocalMedia = 0;
            if (Directory.Exists(_paths.MediaDirectory))
            {
                var localMediaFiles = Directory.GetFiles(_paths.MediaDirectory);
                totalLocalMedia = localMediaFiles.Length;
                foreach (var file in localMediaFiles)
                {
                    var remoteName = "media_" + Path.GetFileName(file);
                    if (!existingRemote.ContainsKey(remoteName))
                    {
                        await UpsertAppDataFileAsync(accessToken, existingRemote, remoteName, file, "application/octet-stream", ct);
                        uploadedMedia++;
                    }
                }
            }

            var now = DateTime.Now;
            var settings = _settingsStore.Load();
            settings.LastSyncAt = now;
            _settingsStore.Save(settings);

            UpdateStatus("Google Drive Güncel");
            var newNote = uploadedMedia > 0 ? $" (+{uploadedMedia} yeni dosya)" : "";
            return new SyncResult(
                true,
                $"Google Drive ile senkronize edildi ({now:HH:mm}) • Veritabanı + Ayarlar + {totalLocalMedia} görsel/PDF{newNote} ✓",
                now,
                CloudBackupFound: true,
                CloudMediaCount: totalLocalMedia);
        }
        catch (HttpRequestException)
        {
            UpdateStatus("Çevrimdışı (Yerel Mod)");
            return new SyncResult(false, "İnternet bağlantısı yok — veriler yerelde güvenle saklanıyor.");
        }
        catch (Exception ex)
        {
            UpdateStatus("Senkronizasyon Hatası");
            return new SyncResult(false, $"Senkronizasyon hatası: {ex.Message}");
        }
    }

    public async Task<SyncResult> RestoreFromCloudAsync(CancellationToken ct = default)
    {
        if (!IsConnected)
            return new SyncResult(false, "Google Drive bağlı değil.");

        try
        {
            UpdateStatus("Buluttan indiriliyor...");
            var accessToken = await EnsureValidAccessTokenAsync(ct);
            if (string.IsNullOrEmpty(accessToken))
                return new SyncResult(false, "Oturum doğrulanamadı.");

            var remoteFiles = await ListAppDataFilesAsync(accessToken, ct);
            if (!remoteFiles.TryGetValue("ajanda.db", out var dbFileId))
                return new SyncResult(false, "Google Drive'da yedek veritabanı bulunamadı.");

            _backupService.CreateBackup("pre_cloud_restore");

            var tempDb = Path.Combine(_paths.BackupsDirectory, $"cloud_download_{DateTime.Now:yyyyMMddHHmmss}.db");
            await DownloadAppDataFileAsync(accessToken, dbFileId, tempDb, ct);

            int downloadedMedia = 0;
            foreach (var kv in remoteFiles.Where(k => k.Key.StartsWith("media_", StringComparison.OrdinalIgnoreCase)))
            {
                var localName = kv.Key["media_".Length..];
                var localPath = Path.Combine(_paths.MediaDirectory, localName);
                if (!File.Exists(localPath))
                {
                    await DownloadAppDataFileAsync(accessToken, kv.Value, localPath, ct);
                    downloadedMedia++;
                }
            }

            // Also merge backed-up user settings (payment cycle day, notifications, etc.)
            if (remoteFiles.TryGetValue("settings.json", out var settingsFileId))
            {
                try
                {
                    var tempSettingsPath = Path.Combine(_paths.BackupsDirectory, $"cloud_settings_{DateTime.Now:yyyyMMddHHmmss}.json");
                    await DownloadAppDataFileAsync(accessToken, settingsFileId, tempSettingsPath, ct);
                    var remoteJson = await File.ReadAllTextAsync(tempSettingsPath, ct);
                    var remoteSettings = JsonSerializer.Deserialize<AppSettings>(remoteJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    try { File.Delete(tempSettingsPath); } catch { }

                    if (remoteSettings != null)
                    {
                        var localSettings = _settingsStore.Load();
                        localSettings.PaymentCycleStartDay = Math.Clamp(remoteSettings.PaymentCycleStartDay, 1, 28);
                        localSettings.PaymentReminderDaysBefore = remoteSettings.PaymentReminderDaysBefore;
                        localSettings.CurrencySymbol = string.IsNullOrWhiteSpace(remoteSettings.CurrencySymbol) ? "TL" : remoteSettings.CurrencySymbol;
                        localSettings.EnableNotifications = remoteSettings.EnableNotifications;
                        localSettings.MinimizeToTrayOnClose = remoteSettings.MinimizeToTrayOnClose;
                        localSettings.AutoLocalBackupEnabled = remoteSettings.AutoLocalBackupEnabled;
                        localSettings.LocalBackupRetentionDays = remoteSettings.LocalBackupRetentionDays;
                        localSettings.ThemeMode = remoteSettings.ThemeMode;
                        localSettings.SidebarPosition = remoteSettings.SidebarPosition;
                        localSettings.WhisperModel = remoteSettings.WhisperModel;
                        localSettings.ShowDashboardStats = remoteSettings.ShowDashboardStats;
                        if (remoteSettings.DashboardLayout is { Count: > 0 })
                            localSettings.DashboardLayout = remoteSettings.DashboardLayout;
                        localSettings.TreeSortMode = remoteSettings.TreeSortMode;
                        localSettings.HasSeededInitialData = true;
                        localSettings.LastSyncAt = DateTime.Now;
                        _settingsStore.Save(localSettings);
                    }
                }
                catch { }
            }

            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Copy(tempDb, _paths.DatabasePath, overwrite: true);
            try { File.Delete(tempDb); } catch { }

            UpdateStatus("Google Drive Güncel");
            var mediaNote = downloadedMedia > 0 ? $" (+{downloadedMedia} görsel/PDF indirildi)" : "";
            return new SyncResult(true, $"Bulut yedeği başarıyla geri yüklendi{mediaNote} ✓", DateTime.Now);
        }
        catch (Exception ex)
        {
            UpdateStatus("Geri Yükleme Hatası");
            return new SyncResult(false, $"Geri yükleme hatası: {ex.Message}");
        }
    }

    private static async Task<Dictionary<string, string>> WaitForOAuthCallbackAsync(TcpListener listener, CancellationToken ct)
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(ct);
            using var stream = client.GetStream();

            var buffer = new byte[8192];
            int bytesRead = await stream.ReadAsync(buffer, ct);
            var requestText = Encoding.UTF8.GetString(buffer, 0, bytesRead);

            var firstLine = requestText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            var parts = firstLine.Split(' ');
            var pathAndQuery = parts.Length >= 2 ? parts[1] : "/";

            // Ignore favicon requests from browser
            if (pathAndQuery.StartsWith("/favicon", StringComparison.OrdinalIgnoreCase))
            {
                var notFound = Encoding.UTF8.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(notFound, ct);
                continue;
            }

            var queryParams = ParseQueryString(pathAndQuery);
            var hasError = queryParams.TryGetValue("error", out var err) && !string.IsNullOrEmpty(err);

            var bodyHtml = !hasError
                ? "<!doctype html><html><head><meta charset='utf-8'><title>Kişisel Ajanda</title></head><body style='font-family:Segoe UI,sans-serif;background:#131822;color:#F1F5F9;display:flex;align-items:center;justify-content:center;height:100vh;margin:0;'><div style='background:#202736;border:1px solid #F59E0B;border-radius:14px;padding:34px 44px;text-align:center;max-width:420px;'><div style='font-size:34px;color:#22C55E;margin-bottom:10px;'>✓</div><h2 style='margin:0 0 8px 0;'>Kişisel Ajanda Bağlandı</h2><p style='color:#94A3B8;margin:0;'>Google Drive yedekleme hazır. Bu tarayıcı sekmesini kapatıp uygulamaya dönebilirsin.</p></div></body></html>"
                : $"<!doctype html><html><head><meta charset='utf-8'><title>Kişisel Ajanda</title></head><body style='font-family:Segoe UI,sans-serif;background:#131822;color:#F87171;display:flex;align-items:center;justify-content:center;height:100vh;margin:0;'><div style='background:#202736;border:1px solid #57262E;border-radius:14px;padding:34px 44px;text-align:center;'><h2>Bağlantı Tamamlanamadı</h2><p>{WebUtility.HtmlEncode(err)}</p></div></body></html>";

            var bodyBytes = Encoding.UTF8.GetBytes(bodyHtml);
            var header = $"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";
            var headerBytes = Encoding.UTF8.GetBytes(header);
            await stream.WriteAsync(headerBytes, ct);
            await stream.WriteAsync(bodyBytes, ct);
            await stream.FlushAsync(ct);

            return queryParams;
        }
    }

    private static Dictionary<string, string> ParseQueryString(string pathAndQuery)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var qIndex = pathAndQuery.IndexOf('?');
        if (qIndex < 0 || qIndex == pathAndQuery.Length - 1) return result;

        var query = pathAndQuery[(qIndex + 1)..];
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq > 0)
            {
                var k = Uri.UnescapeDataString(pair[..eq].Replace('+', ' '));
                var v = Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
                result[k] = v;
            }
        }
        return result;
    }

    private async Task<string?> EnsureValidAccessTokenAsync(CancellationToken ct)
    {
        if (_token == null) return null;
        if (!string.IsNullOrEmpty(_token.AccessToken) && DateTime.UtcNow < _token.ExpiresAtUtc)
            return _token.AccessToken;

        var cid = string.IsNullOrWhiteSpace(_token.ClientId) ? GoogleOAuthConfig.ClientId : _token.ClientId;
        var sec = string.IsNullOrWhiteSpace(_token.ClientSecret) ? GoogleOAuthConfig.ClientSecret : _token.ClientSecret;

        var form = new Dictionary<string, string>
        {
            ["client_id"] = cid,
            ["refresh_token"] = _token.RefreshToken,
            ["grant_type"] = "refresh_token"
        };
        if (!string.IsNullOrWhiteSpace(sec))
            form["client_secret"] = sec;

        var resp = await _http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), ct);
        if (!resp.IsSuccessStatusCode) return null;

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        _token.AccessToken = root.GetProperty("access_token").GetString() ?? "";
        _token.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(root.TryGetProperty("expires_in", out var ei) ? ei.GetInt32() - 60 : 3000);
        SaveToken();
        return _token.AccessToken;
    }

    private async Task<string?> FetchUserEmailAsync(string accessToken, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v2/userinfo");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            return doc.RootElement.TryGetProperty("email", out var em) ? em.GetString() : null;
        }
        catch { return null; }
    }

    private async Task<Dictionary<string, string>> ListAppDataFilesAsync(string accessToken, CancellationToken ct)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{DriveFilesEndpoint}?spaces=appDataFolder&fields=files(id,name)&pageSize=200");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (doc.RootElement.TryGetProperty("files", out var files))
        {
            foreach (var f in files.EnumerateArray())
            {
                var name = f.GetProperty("name").GetString();
                var id = f.GetProperty("id").GetString();
                if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(id))
                    map[name] = id;
            }
        }
        return map;
    }

    private async Task UpsertAppDataFileAsync(
        string accessToken,
        Dictionary<string, string> existingRemote,
        string remoteName,
        string localPath,
        string mimeType,
        CancellationToken ct)
    {
        var fileBytes = await File.ReadAllBytesAsync(localPath, ct);

        if (existingRemote.TryGetValue(remoteName, out var existingId))
        {
            using var req = new HttpRequestMessage(HttpMethod.Patch, $"{DriveUploadEndpoint}/{existingId}?uploadType=media");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            req.Content = new ByteArrayContent(fileBytes);
            req.Content.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
            var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
        }
        else
        {
            var metadataJson = JsonSerializer.Serialize(new { name = remoteName, parents = new[] { "appDataFolder" } });
            var multipart = new MultipartContent("related");
            multipart.Add(new StringContent(metadataJson, Encoding.UTF8, "application/json"));
            var bin = new ByteArrayContent(fileBytes);
            bin.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
            multipart.Add(bin);

            using var req = new HttpRequestMessage(HttpMethod.Post, $"{DriveUploadEndpoint}?uploadType=multipart");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            req.Content = multipart;
            var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
        }
    }

    private async Task DownloadAppDataFileAsync(string accessToken, string fileId, string destPath, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{DriveFilesEndpoint}/{fileId}?alt=media");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
        await File.WriteAllBytesAsync(destPath, bytes, ct);
    }

    private void SaveToken()
    {
        if (_token == null) return;
        try
        {
            var json = JsonSerializer.Serialize(_token);
            var plain = Encoding.UTF8.GetBytes(json);
            var encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(_paths.DriveTokenPath, encrypted);
        }
        catch { }
    }

    private void LoadToken()
    {
        try
        {
            if (!File.Exists(_paths.DriveTokenPath)) return;
            var encrypted = File.ReadAllBytes(_paths.DriveTokenPath);
            var plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            _token = JsonSerializer.Deserialize<OAuthTokenData>(Encoding.UTF8.GetString(plain));
        }
        catch
        {
            _token = null;
        }
    }

    private static string GenerateCodeVerifier()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string GenerateCodeChallenge(string verifier)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private class OAuthTokenData
    {
        public string AccessToken { get; set; } = "";
        public string RefreshToken { get; set; } = "";
        public DateTime ExpiresAtUtc { get; set; }
        public string ClientId { get; set; } = "";
        public string ClientSecret { get; set; } = "";
    }
}
