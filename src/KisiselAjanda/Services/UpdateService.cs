using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace KisiselAjanda.Services;

public record UpdateInfo(
    Version CurrentVersion,
    Version LatestVersion,
    string TagName,
    string ReleaseTitle,
    string ReleaseNotes,
    string ReleasePageUrl,
    string? InstallerDownloadUrl,
    string? InstallerFileName,
    long InstallerSizeBytes)
{
    public bool IsUpdateAvailable => LatestVersion > CurrentVersion;
    public string FormattedSize => InstallerSizeBytes <= 0
        ? ""
        : InstallerSizeBytes < 1024 * 1024
            ? $"{InstallerSizeBytes / 1024.0:0.0} KB"
            : $"{InstallerSizeBytes / (1024.0 * 1024.0):0.0} MB";
}

public record UpdateCheckResult(bool Success, UpdateInfo? UpdateInfo, string Message);

public class UpdateService
{
    public const string GitHubOwner = "ogzhnylcn";
    public const string GitHubRepo = "KisiselAjanda";
    public static string ReleasesPageUrl => $"https://github.com/{GitHubOwner}/{GitHubRepo}/releases";
    private static string LatestReleaseApiUrl => $"https://api.github.com/repos/{GitHubOwner}/{GitHubRepo}/releases/latest";

    private readonly HttpClient _http;

    public Version CurrentVersion { get; }

    public UpdateService(HttpClient? httpClient = null, Version? currentVersionOverride = null)
    {
        CurrentVersion = currentVersionOverride ?? GetAssemblyVersion();
        _http = httpClient ?? CreateHttpClient(CurrentVersion);
    }

    private static HttpClient CreateHttpClient(Version version)
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"KisiselAjanda/{version.ToString(3)}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static Version GetAssemblyVersion()
    {
        var asmVer = Assembly.GetExecutingAssembly().GetName().Version;
        if (asmVer == null) return new Version(1, 0, 0);
        return new Version(asmVer.Major, asmVer.Minor, Math.Max(0, asmVer.Build));
    }

    public static Version? ParseTagVersion(string? tagName)
    {
        if (string.IsNullOrWhiteSpace(tagName)) return null;
        var cleaned = tagName.Trim().TrimStart('v', 'V');
        var dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0) cleaned = cleaned[..dashIdx];

        if (Version.TryParse(cleaned, out var ver))
            return new Version(ver.Major, Math.Max(0, ver.Minor), Math.Max(0, ver.Build));
        return null;
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync(LatestReleaseApiUrl, ct);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(true, null, "Henüz yayınlanmış bir güncelleme yok (Uygulama güncel ✓).");
            }

            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, null, $"Güncelleme kontrolü başarısız oldu (HTTP {(int)resp.StatusCode}).");
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            return ParseReleaseJson(json, CurrentVersion);
        }
        catch (HttpRequestException)
        {
            return new UpdateCheckResult(false, null, "İnternet bağlantısı yok — çevrimdışı modda çalışılıyor.");
        }
        catch (TaskCanceledException)
        {
            return new UpdateCheckResult(false, null, "Güncelleme kontrolü zaman aşımına uğradı.");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, null, $"Güncelleme kontrol hatası: {ex.Message}");
        }
    }

    public static UpdateCheckResult ParseReleaseJson(string json, Version currentVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var tagName = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        var latestVer = ParseTagVersion(tagName);
        if (latestVer == null)
            return new UpdateCheckResult(false, null, $"Geçersiz sürüm etiketi: {tagName}");

        var releaseName = root.TryGetProperty("name", out var nm) ? nm.GetString() ?? tagName : tagName;
        var body = root.TryGetProperty("body", out var bd) ? bd.GetString() ?? "" : "";
        var htmlUrl = root.TryGetProperty("html_url", out var hu) ? hu.GetString() ?? ReleasesPageUrl : ReleasesPageUrl;

        string? downloadUrl = null;
        string? fileName = null;
        long sizeBytes = 0;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            // Prefer Setup .exe installer asset
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                var url = asset.TryGetProperty("browser_download_url", out var au) ? au.GetString() ?? "" : "";
                var size = asset.TryGetProperty("size", out var asz) ? asz.GetInt64() : 0;

                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = url;
                    fileName = name;
                    sizeBytes = size;
                    if (name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                        break;
                }
            }
        }

        var info = new UpdateInfo(
            currentVersion,
            latestVer,
            tagName,
            string.IsNullOrWhiteSpace(releaseName) ? $"v{latestVer.ToString(3)}" : releaseName,
            string.IsNullOrWhiteSpace(body) ? "Hata düzeltmeleri ve iyileştirmeler." : body.Trim(),
            htmlUrl,
            downloadUrl,
            fileName,
            sizeBytes);

        var msg = info.IsUpdateAvailable
            ? $"Yeni sürüm mevcut: v{latestVer.ToString(3)}"
            : $"Uygulamanız güncel (v{currentVersion.ToString(3)}) ✓";

        return new UpdateCheckResult(true, info, msg);
    }

    public async Task<string> DownloadInstallerAsync(
        UpdateInfo info,
        IProgress<(double Percent, long DownloadedBytes, long TotalBytes)>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.InstallerDownloadUrl))
            throw new InvalidOperationException("Bu sürümde indirilebilir Setup.exe dosyası bulunamadı.");

        var tempDir = Path.Combine(Path.GetTempPath(), "KisiselAjanda_Update");
        Directory.CreateDirectory(tempDir);

        var safeName = string.IsNullOrWhiteSpace(info.InstallerFileName)
            ? $"KisiselAjanda-Setup-{info.LatestVersion.ToString(3)}.exe"
            : Path.GetFileName(info.InstallerFileName);
        var destPath = Path.Combine(tempDir, safeName);

        using var downloadHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        downloadHttp.DefaultRequestHeaders.UserAgent.ParseAdd($"KisiselAjanda/{CurrentVersion.ToString(3)}");

        using var resp = await downloadHttp.GetAsync(info.InstallerDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        var totalBytes = resp.Content.Headers.ContentLength ?? info.InstallerSizeBytes;
        await using var netStream = await resp.Content.ReadAsStreamAsync(ct);
        await using var fileStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

        var buffer = new byte[81920];
        long downloaded = 0;
        int read;
        while ((read = await netStream.ReadAsync(buffer, ct)) > 0)
        {
            await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
            downloaded += read;
            double pct = totalBytes > 0 ? Math.Min(100.0, downloaded * 100.0 / totalBytes) : 0;
            progress?.Report((pct, downloaded, totalBytes));
        }

        progress?.Report((100.0, downloaded, totalBytes > 0 ? totalBytes : downloaded));
        return destPath;
    }

    public static void LaunchSilentInstaller(string installerPath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/SILENT /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS /SP-",
            UseShellExecute = true
        };
        Process.Start(psi);
    }
}
