using System.IO;
using KisiselAjanda.Data;
using Microsoft.Data.Sqlite;

namespace KisiselAjanda.Services;

public record BackupFileInfo(string FileName, string FullPath, DateTime CreatedAt, long SizeBytes)
{
    public string FormattedSize => SizeBytes < 1024 * 1024
        ? $"{Math.Max(1, SizeBytes / 1024)} KB"
        : $"{SizeBytes / (1024.0 * 1024.0):0.0} MB";
}

public class BackupService
{
    private readonly DatabaseContext _db;
    private readonly AppPaths _paths;

    public BackupService(DatabaseContext db, AppPaths paths)
    {
        _db = db;
        _paths = paths;
    }

    public string CreateBackup(string prefix = "ajanda_backup")
    {
        _paths.EnsureDirectories();
        var fileName = $"{prefix}_{DateTime.Now:yyyyMMdd_HHmmss}.db";
        var destPath = Path.Combine(_paths.BackupsDirectory, fileName);

        using var source = _db.CreateConnection();
        using var destination = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = destPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString());
        destination.Open();
        source.BackupDatabase(destination);
        SqliteConnection.ClearPool(destination);

        return destPath;
    }

    public string? EnsureDailyBackup(int retentionDays = 7)
    {
        _paths.EnsureDirectories();
        var todayPrefix = $"ajanda_daily_{DateTime.Today:yyyyMMdd}";
        var existingToday = Directory.GetFiles(_paths.BackupsDirectory, $"{todayPrefix}*.db");
        string? created = null;

        if (existingToday.Length == 0 && File.Exists(_paths.DatabasePath))
        {
            created = CreateBackup("ajanda_daily");
        }

        PruneOldBackups(retentionDays);
        return created;
    }

    public int PruneOldBackups(int retentionDays = 7)
    {
        if (!Directory.Exists(_paths.BackupsDirectory)) return 0;
        var dailyFiles = Directory.GetFiles(_paths.BackupsDirectory, "ajanda_daily_*.db")
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.CreationTimeUtc)
            .ToList();

        int deleted = 0;
        for (int i = Math.Max(1, retentionDays); i < dailyFiles.Count; i++)
        {
            try
            {
                dailyFiles[i].Delete();
                deleted++;
            }
            catch { }
        }
        return deleted;
    }

    public List<BackupFileInfo> ListBackups()
    {
        if (!Directory.Exists(_paths.BackupsDirectory)) return new();
        return Directory.GetFiles(_paths.BackupsDirectory, "*.db")
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => new BackupFileInfo(f.Name, f.FullName, f.LastWriteTime, f.Length))
            .ToList();
    }
}
