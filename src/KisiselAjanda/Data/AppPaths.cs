using System.IO;

namespace KisiselAjanda.Data;

public class AppPaths
{
    public string BaseDirectory { get; }
    public string DatabasePath => Path.Combine(BaseDirectory, "ajanda.db");
    public string MediaDirectory => Path.Combine(BaseDirectory, "Media");
    public string BackupsDirectory => Path.Combine(BaseDirectory, "Backups");
    public string ModelsDirectory => Path.Combine(BaseDirectory, "Models");
    public string SettingsPath => Path.Combine(BaseDirectory, "settings.json");
    public string DriveTokenPath => Path.Combine(BaseDirectory, "drive_token.dat");

    public AppPaths(string? customBaseDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(customBaseDirectory))
        {
            BaseDirectory = customBaseDirectory;
        }
        else
        {
            var exeDir = AppDomain.CurrentDomain.BaseDirectory;
            var portableFlag = Path.Combine(exeDir, "portable.flag");
            BaseDirectory = File.Exists(portableFlag)
                ? Path.Combine(exeDir, "Data")
                : Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "KisiselAjanda");
        }

        EnsureDirectories();
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(BaseDirectory);
        Directory.CreateDirectory(MediaDirectory);
        Directory.CreateDirectory(BackupsDirectory);
        Directory.CreateDirectory(ModelsDirectory);
    }

    public string ResolveMediaPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return string.Empty;
        if (Path.IsPathRooted(relativePath)) return relativePath;
        return Path.Combine(BaseDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
    }
}
