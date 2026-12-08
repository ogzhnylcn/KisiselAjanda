using Microsoft.Data.Sqlite;

namespace KisiselAjanda.Data;

public class DatabaseContext
{
    public string ConnectionString { get; }
    public AppPaths Paths { get; }

    public DatabaseContext(AppPaths paths)
    {
        Paths = paths;
        Paths.EnsureDirectories();
        ConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = paths.DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Default
        }.ToString();
    }

    public SqliteConnection CreateConnection()
    {
        var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    public void Initialize()
    {
        using var conn = CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Categories (
                Id TEXT PRIMARY KEY,
                ParentId TEXT NULL,
                Name TEXT NOT NULL,
                IconKey TEXT NOT NULL DEFAULT 'folder',
                ColorHex TEXT NOT NULL DEFAULT '#F59E0B',
                Status INTEGER NOT NULL DEFAULT 0,
                IsPinned INTEGER NOT NULL DEFAULT 0,
                SortOrder INTEGER NOT NULL DEFAULT 0,
                ViewMode INTEGER NOT NULL DEFAULT 0,
                DueDate TEXT NULL,
                MaintenanceIntervalDays INTEGER NULL,
                LastCheckedAt TEXT NULL,
                NextCheckAt TEXT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                DeletedAt TEXT NULL,
                FOREIGN KEY (ParentId) REFERENCES Categories(Id) ON DELETE SET NULL
            );

            CREATE TABLE IF NOT EXISTS Notes (
                Id TEXT PRIMARY KEY,
                CategoryId TEXT NULL,
                Title TEXT NOT NULL,
                IconKey TEXT NOT NULL DEFAULT 'file-text',
                ColorHex TEXT NOT NULL DEFAULT '#94A3B8',
                Status INTEGER NOT NULL DEFAULT 0,
                IsTask INTEGER NOT NULL DEFAULT 0,
                IsTaskCompleted INTEGER NOT NULL DEFAULT 0,
                IsPinned INTEGER NOT NULL DEFAULT 0,
                SortOrder INTEGER NOT NULL DEFAULT 0,
                DueDate TEXT NULL,
                MaintenanceIntervalDays INTEGER NULL,
                LastCheckedAt TEXT NULL,
                NextCheckAt TEXT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                DeletedAt TEXT NULL,
                FOREIGN KEY (CategoryId) REFERENCES Categories(Id) ON DELETE SET NULL
            );

            CREATE TABLE IF NOT EXISTS NoteBlocks (
                Id TEXT PRIMARY KEY,
                NoteId TEXT NOT NULL,
                Type INTEGER NOT NULL DEFAULT 0,
                SortOrder INTEGER NOT NULL DEFAULT 0,
                Content TEXT NOT NULL DEFAULT '',
                Language TEXT NOT NULL DEFAULT 'csharp',
                ImageRelativePath TEXT NOT NULL DEFAULT '',
                ImageCaption TEXT NOT NULL DEFAULT '',
                ChecklistJson TEXT NOT NULL DEFAULT '[]',
                PosX REAL NOT NULL DEFAULT 24,
                PosY REAL NOT NULL DEFAULT 24,
                BlockWidth REAL NOT NULL DEFAULT 520,
                BlockHeight REAL NOT NULL DEFAULT 0,
                ZIndex INTEGER NOT NULL DEFAULT 0,
                FOREIGN KEY (NoteId) REFERENCES Notes(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS Payments (
                Id TEXT PRIMARY KEY,
                Title TEXT NOT NULL,
                Amount REAL NOT NULL DEFAULT 0,
                Currency TEXT NOT NULL DEFAULT 'TL',
                DueDate TEXT NOT NULL,
                Recurrence INTEGER NOT NULL DEFAULT 1,
                CategoryTag TEXT NOT NULL DEFAULT 'Abonelik',
                Notes TEXT NOT NULL DEFAULT '',
                IsPaid INTEGER NOT NULL DEFAULT 0,
                LastPaidAt TEXT NULL,
                NotifyDaysBefore INTEGER NOT NULL DEFAULT 3,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                DeletedAt TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS PaymentHistory (
                Id TEXT PRIMARY KEY,
                PaymentId TEXT NOT NULL,
                PaymentTitle TEXT NOT NULL,
                Amount REAL NOT NULL,
                Currency TEXT NOT NULL DEFAULT 'TL',
                DueDateForPeriod TEXT NOT NULL,
                PaidAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Templates (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                Description TEXT NOT NULL DEFAULT '',
                IconKey TEXT NOT NULL DEFAULT 'sparkles',
                ColorHex TEXT NOT NULL DEFAULT '#F59E0B',
                DefaultStatus INTEGER NOT NULL DEFAULT 0,
                DefaultIsTask INTEGER NOT NULL DEFAULT 0,
                BlocksJson TEXT NOT NULL DEFAULT '[]',
                IsBuiltIn INTEGER NOT NULL DEFAULT 0,
                SortOrder INTEGER NOT NULL DEFAULT 0,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS NotificationLog (
                NotificationKey TEXT PRIMARY KEY,
                SentDate TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS IX_Categories_ParentId ON Categories(ParentId);
            CREATE INDEX IF NOT EXISTS IX_Notes_CategoryId ON Notes(CategoryId);
            CREATE INDEX IF NOT EXISTS IX_NoteBlocks_NoteId ON NoteBlocks(NoteId);
            CREATE INDEX IF NOT EXISTS IX_Payments_DueDate ON Payments(DueDate);

            CREATE VIRTUAL TABLE IF NOT EXISTS SearchIndex USING fts5(
                EntityId UNINDEXED,
                EntityType UNINDEXED,
                Title,
                Body,
                tokenize='unicode61'
            );
            """;
        cmd.ExecuteNonQuery();
        MigrateSchema(conn);
    }

    private static void MigrateSchema(SqliteConnection conn)
    {
        var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA table_info(NoteBlocks);";
            using var r = pragma.ExecuteReader();
            while (r.Read())
                existingCols.Add(r.GetString(1));
        }

        void EnsureCol(string colName, string definition)
        {
            if (existingCols.Contains(colName)) return;
            using var alter = conn.CreateCommand();
            alter.CommandText = $"ALTER TABLE NoteBlocks ADD COLUMN {colName} {definition};";
            alter.ExecuteNonQuery();
        }

        EnsureCol("PosX", "REAL NOT NULL DEFAULT 24");
        EnsureCol("PosY", "REAL NOT NULL DEFAULT 24");
        EnsureCol("BlockWidth", "REAL NOT NULL DEFAULT 520");
        EnsureCol("BlockHeight", "REAL NOT NULL DEFAULT 0");
        EnsureCol("ZIndex", "INTEGER NOT NULL DEFAULT 0");
    }
}
