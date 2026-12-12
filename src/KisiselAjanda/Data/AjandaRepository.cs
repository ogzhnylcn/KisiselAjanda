using System.Globalization;
using System.Text;
using System.Text.Json;
using KisiselAjanda.Models;
using Microsoft.Data.Sqlite;

namespace KisiselAjanda.Data;

public class AjandaRepository
{
    public const int MaxCategoryDepth = 4;
    public const int TrashRetentionDays = 30;

    private readonly DatabaseContext _db;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public event Action? DataChanged;

    public AjandaRepository(DatabaseContext db)
    {
        _db = db;
    }

    private void RaiseDataChanged() => DataChanged?.Invoke();

    #region Categories

    public List<CategoryItem> GetAllCategories(bool includeDeleted = false)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = includeDeleted
            ? "SELECT * FROM Categories ORDER BY SortOrder, Name;"
            : "SELECT * FROM Categories WHERE DeletedAt IS NULL ORDER BY SortOrder, Name;";

        var list = new List<CategoryItem>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadCategory(reader));
        }
        return list;
    }

    public CategoryItem? GetCategoryById(string id)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Categories WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadCategory(reader) : null;
    }

    public int GetCategoryDepth(string? categoryId)
    {
        if (string.IsNullOrEmpty(categoryId)) return 0;

        var all = GetAllCategories(includeDeleted: true).ToDictionary(c => c.Id);
        var depth = 0;
        var currentId = categoryId;
        var visited = new HashSet<string>();

        while (!string.IsNullOrEmpty(currentId) && all.TryGetValue(currentId, out var cat))
        {
            if (!visited.Add(currentId)) break;
            depth++;
            currentId = cat.ParentId;
        }
        return depth;
    }

    public int GetCategorySubtreeHeight(string categoryId)
    {
        var all = GetAllCategories(includeDeleted: false);
        var byParent = all.Where(c => c.ParentId != null)
            .GroupBy(c => c.ParentId!)
            .ToDictionary(g => g.Key, g => g.ToList());

        int ComputeHeight(string id, HashSet<string> visited)
        {
            if (!visited.Add(id)) return 1;
            if (!byParent.TryGetValue(id, out var children) || children.Count == 0)
                return 1;
            return 1 + children.Max(ch => ComputeHeight(ch.Id, visited));
        }

        return ComputeHeight(categoryId, new HashSet<string>());
    }

    public bool IsDescendantOf(string candidateDescendantId, string ancestorId)
    {
        var all = GetAllCategories(includeDeleted: true).ToDictionary(c => c.Id);
        var current = candidateDescendantId;
        var visited = new HashSet<string>();
        while (!string.IsNullOrEmpty(current) && all.TryGetValue(current, out var cat))
        {
            if (!visited.Add(current)) break;
            if (cat.ParentId == ancestorId) return true;
            current = cat.ParentId;
        }
        return false;
    }

    public CategoryItem SaveCategory(CategoryItem category)
    {
        var parentDepth = GetCategoryDepth(category.ParentId);
        if (parentDepth + 1 > MaxCategoryDepth)
            throw new InvalidOperationException($"Kategori ağacı en fazla {MaxCategoryDepth} katman derinlikte olabilir.");

        category.UpdatedAt = DateTime.Now;
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Categories (
                Id, ParentId, Name, IconKey, ColorHex, Status, IsPinned, SortOrder, ViewMode,
                DueDate, MaintenanceIntervalDays, LastCheckedAt, NextCheckAt, CreatedAt, UpdatedAt, DeletedAt
            ) VALUES (
                $id, $parentId, $name, $iconKey, $colorHex, $status, $isPinned, $sortOrder, $viewMode,
                $dueDate, $maintDays, $lastChecked, $nextCheck, $createdAt, $updatedAt, $deletedAt
            )
            ON CONFLICT(Id) DO UPDATE SET
                ParentId = excluded.ParentId,
                Name = excluded.Name,
                IconKey = excluded.IconKey,
                ColorHex = excluded.ColorHex,
                Status = excluded.Status,
                IsPinned = excluded.IsPinned,
                SortOrder = excluded.SortOrder,
                ViewMode = excluded.ViewMode,
                DueDate = excluded.DueDate,
                MaintenanceIntervalDays = excluded.MaintenanceIntervalDays,
                LastCheckedAt = excluded.LastCheckedAt,
                NextCheckAt = excluded.NextCheckAt,
                UpdatedAt = excluded.UpdatedAt,
                DeletedAt = excluded.DeletedAt;
            """;
        BindCategoryParams(cmd, category);
        cmd.ExecuteNonQuery();

        UpdateSearchIndexForCategory(conn, category);
        RaiseDataChanged();
        return category;
    }

    public void MoveCategory(string categoryId, string? newParentId)
    {
        if (categoryId == newParentId)
            throw new InvalidOperationException("Bir kategori kendi içine taşınamaz.");

        if (!string.IsNullOrEmpty(newParentId) && IsDescendantOf(newParentId, categoryId))
            throw new InvalidOperationException("Bir kategori kendi alt kategorisinin içine taşınamaz.");

        var cat = GetCategoryById(categoryId)
            ?? throw new InvalidOperationException("Kategori bulunamadı.");

        var targetParentDepth = GetCategoryDepth(newParentId);
        var subtreeHeight = GetCategorySubtreeHeight(categoryId);
        if (targetParentDepth + subtreeHeight > MaxCategoryDepth)
            throw new InvalidOperationException($"Taşıma işlemi maksimum {MaxCategoryDepth} katman derinlik sınırını aşıyor.");

        cat.ParentId = newParentId;
        SaveCategory(cat);
    }

    public void SoftDeleteCategory(string categoryId)
    {
        var now = DateTime.Now;
        var allCats = GetAllCategories(includeDeleted: false);
        var idsToDelete = new HashSet<string> { categoryId };

        bool added;
        do
        {
            added = false;
            foreach (var c in allCats)
            {
                if (c.ParentId != null && idsToDelete.Contains(c.ParentId) && idsToDelete.Add(c.Id))
                    added = true;
            }
        } while (added);

        using var conn = _db.CreateConnection();
        using var tx = conn.BeginTransaction();
        var stamp = ToIso(now);

        foreach (var id in idsToDelete)
        {
            using (var c1 = conn.CreateCommand())
            {
                c1.Transaction = tx;
                c1.CommandText = "UPDATE Categories SET DeletedAt = $del, IsPinned = 0, UpdatedAt = $del WHERE Id = $id;";
                c1.Parameters.AddWithValue("$del", stamp);
                c1.Parameters.AddWithValue("$id", id);
                c1.ExecuteNonQuery();
            }
            RemoveFromSearchIndex(conn, tx, id, "Category");

            // Soft delete notes under this category
            var noteIds = new List<string>();
            using (var c2 = conn.CreateCommand())
            {
                c2.Transaction = tx;
                c2.CommandText = "SELECT Id FROM Notes WHERE CategoryId = $cid AND DeletedAt IS NULL;";
                c2.Parameters.AddWithValue("$cid", id);
                using var r = c2.ExecuteReader();
                while (r.Read()) noteIds.Add(r.GetString(0));
            }
            foreach (var nid in noteIds)
            {
                using var c3 = conn.CreateCommand();
                c3.Transaction = tx;
                c3.CommandText = "UPDATE Notes SET DeletedAt = $del, IsPinned = 0, UpdatedAt = $del WHERE Id = $id;";
                c3.Parameters.AddWithValue("$del", stamp);
                c3.Parameters.AddWithValue("$id", nid);
                c3.ExecuteNonQuery();
                RemoveFromSearchIndex(conn, tx, nid, "Note");
            }
        }

        tx.Commit();
        RaiseDataChanged();
    }

    #endregion

    #region Notes & Blocks

    public List<NoteItem> GetAllNotes(bool includeDeleted = false, bool includeBlocks = false)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = includeDeleted
            ? "SELECT * FROM Notes ORDER BY SortOrder, UpdatedAt DESC;"
            : "SELECT * FROM Notes WHERE DeletedAt IS NULL ORDER BY SortOrder, UpdatedAt DESC;";

        var notes = new List<NoteItem>();
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                notes.Add(ReadNote(reader));
            }
        }

        if (includeBlocks && notes.Count > 0)
        {
            var blocksByNote = LoadAllBlocks(conn);
            foreach (var n in notes)
            {
                if (blocksByNote.TryGetValue(n.Id, out var bl))
                    n.Blocks = bl;
            }
        }
        return notes;
    }

    public NoteItem? GetNoteById(string id, bool includeBlocks = true)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Notes WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);

        NoteItem? note = null;
        using (var reader = cmd.ExecuteReader())
        {
            if (reader.Read()) note = ReadNote(reader);
        }

        if (note != null && includeBlocks)
        {
            note.Blocks = GetBlocksForNote(conn, note.Id);
        }
        return note;
    }

    public NoteItem SaveNote(NoteItem note, bool saveBlocks = true)
    {
        note.UpdatedAt = DateTime.Now;
        using var conn = _db.CreateConnection();
        using var tx = conn.BeginTransaction();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO Notes (
                    Id, CategoryId, Title, IconKey, ColorHex, Status, IsTask, IsTaskCompleted,
                    IsPinned, SortOrder, DueDate, MaintenanceIntervalDays, LastCheckedAt, NextCheckAt,
                    CreatedAt, UpdatedAt, DeletedAt
                ) VALUES (
                    $id, $catId, $title, $iconKey, $colorHex, $status, $isTask, $isTaskCompleted,
                    $isPinned, $sortOrder, $dueDate, $maintDays, $lastChecked, $nextCheck,
                    $createdAt, $updatedAt, $deletedAt
                )
                ON CONFLICT(Id) DO UPDATE SET
                    CategoryId = excluded.CategoryId,
                    Title = excluded.Title,
                    IconKey = excluded.IconKey,
                    ColorHex = excluded.ColorHex,
                    Status = excluded.Status,
                    IsTask = excluded.IsTask,
                    IsTaskCompleted = excluded.IsTaskCompleted,
                    IsPinned = excluded.IsPinned,
                    SortOrder = excluded.SortOrder,
                    DueDate = excluded.DueDate,
                    MaintenanceIntervalDays = excluded.MaintenanceIntervalDays,
                    LastCheckedAt = excluded.LastCheckedAt,
                    NextCheckAt = excluded.NextCheckAt,
                    UpdatedAt = excluded.UpdatedAt,
                    DeletedAt = excluded.DeletedAt;
                """;
            BindNoteParams(cmd, note);
            cmd.ExecuteNonQuery();
        }

        if (saveBlocks)
        {
            using (var del = conn.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM NoteBlocks WHERE NoteId = $nid;";
                del.Parameters.AddWithValue("$nid", note.Id);
                del.ExecuteNonQuery();
            }

            for (int i = 0; i < note.Blocks.Count; i++)
            {
                var block = note.Blocks[i];
                block.NoteId = note.Id;
                block.SortOrder = i;
                if (string.IsNullOrWhiteSpace(block.Id))
                    block.Id = Guid.NewGuid().ToString("N");

                using var ins = conn.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT INTO NoteBlocks (
                        Id, NoteId, Type, SortOrder, Content, Language, ImageRelativePath, ImageCaption, ChecklistJson,
                        PosX, PosY, BlockWidth, BlockHeight, ZIndex
                    ) VALUES (
                        $id, $nid, $type, $order, $content, $lang, $imgPath, $imgCaption, $checkJson,
                        $posX, $posY, $width, $height, $zIndex
                    );
                    """;
                ins.Parameters.AddWithValue("$id", block.Id);
                ins.Parameters.AddWithValue("$nid", block.NoteId);
                ins.Parameters.AddWithValue("$type", (int)block.Type);
                ins.Parameters.AddWithValue("$order", block.SortOrder);
                ins.Parameters.AddWithValue("$content", block.Content ?? string.Empty);
                ins.Parameters.AddWithValue("$lang", block.Language ?? "csharp");
                ins.Parameters.AddWithValue("$imgPath", block.ImageRelativePath ?? string.Empty);
                ins.Parameters.AddWithValue("$imgCaption", block.ImageCaption ?? string.Empty);
                ins.Parameters.AddWithValue("$checkJson", JsonSerializer.Serialize(block.ChecklistItems ?? new(), JsonOptions));
                ins.Parameters.AddWithValue("$posX", block.PosX);
                ins.Parameters.AddWithValue("$posY", block.PosY);
                ins.Parameters.AddWithValue("$width", block.BlockWidth > 0 ? block.BlockWidth : 520);
                ins.Parameters.AddWithValue("$height", block.BlockHeight >= 0 ? block.BlockHeight : 0);
                ins.Parameters.AddWithValue("$zIndex", block.ZIndex);
                ins.ExecuteNonQuery();
            }
        }
        else
        {
            note.Blocks = GetBlocksForNote(conn, note.Id, tx);
        }

        UpdateSearchIndexForNote(conn, tx, note);
        tx.Commit();
        RaiseDataChanged();
        return note;
    }

    public void MoveNote(string noteId, string? newCategoryId)
    {
        var note = GetNoteById(noteId, includeBlocks: false)
            ?? throw new InvalidOperationException("Not bulunamadı.");
        note.CategoryId = newCategoryId;
        SaveNote(note, saveBlocks: false);
    }

    public void SoftDeleteNote(string noteId)
    {
        using var conn = _db.CreateConnection();
        using var tx = conn.BeginTransaction();
        var stamp = ToIso(DateTime.Now);
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Notes SET DeletedAt = $del, IsPinned = 0, UpdatedAt = $del WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$del", stamp);
            cmd.Parameters.AddWithValue("$id", noteId);
            cmd.ExecuteNonQuery();
        }
        RemoveFromSearchIndex(conn, tx, noteId, "Note");
        tx.Commit();
        RaiseDataChanged();
    }

    #endregion

    #region Maintenance

    public List<MaintenanceDueItem> GetMaintenanceDueItems()
    {
        var list = new List<MaintenanceDueItem>();

        foreach (var cat in GetAllCategories().Where(c => c.IsMaintenanceDue))
        {
            list.Add(new MaintenanceDueItem
            {
                Id = cat.Id,
                IsCategory = true,
                Title = cat.Name,
                IconKey = cat.IconKey,
                ColorHex = cat.ColorHex,
                IntervalDays = cat.MaintenanceIntervalDays ?? 30,
                LastCheckedAt = cat.LastCheckedAt,
                NextCheckAt = cat.NextCheckAt!.Value
            });
        }

        foreach (var note in GetAllNotes().Where(n => n.IsMaintenanceDue))
        {
            list.Add(new MaintenanceDueItem
            {
                Id = note.Id,
                IsCategory = false,
                Title = note.Title,
                IconKey = note.IconKey,
                ColorHex = note.ColorHex,
                IntervalDays = note.MaintenanceIntervalDays ?? 30,
                LastCheckedAt = note.LastCheckedAt,
                NextCheckAt = note.NextCheckAt!.Value
            });
        }

        return list.OrderBy(x => x.NextCheckAt).ToList();
    }

    public void SetMaintenanceReminder(string id, bool isCategory, int intervalDays, DateTime? customNextDate = null)
    {
        var nextDate = customNextDate?.Date ?? DateTime.Today.AddDays(Math.Max(1, intervalDays));
        if (isCategory)
        {
            var cat = GetCategoryById(id) ?? throw new InvalidOperationException("Kategori bulunamadı.");
            cat.Status = ItemStatus.Completed;
            cat.MaintenanceIntervalDays = Math.Max(1, intervalDays);
            cat.LastCheckedAt ??= DateTime.Now;
            cat.NextCheckAt = nextDate;
            SaveCategory(cat);
        }
        else
        {
            var note = GetNoteById(id, includeBlocks: false) ?? throw new InvalidOperationException("Not bulunamadı.");
            note.Status = ItemStatus.Completed;
            note.MaintenanceIntervalDays = Math.Max(1, intervalDays);
            note.LastCheckedAt ??= DateTime.Now;
            note.NextCheckAt = nextDate;
            SaveNote(note, saveBlocks: false);
        }
    }

    public void MarkMaintenanceUpToDate(string id, bool isCategory)
    {
        if (isCategory)
        {
            var cat = GetCategoryById(id) ?? throw new InvalidOperationException("Kategori bulunamadı.");
            var interval = cat.MaintenanceIntervalDays is > 0 ? cat.MaintenanceIntervalDays.Value : 30;
            cat.Status = ItemStatus.Completed;
            cat.LastCheckedAt = DateTime.Now;
            cat.NextCheckAt = DateTime.Today.AddDays(interval);
            SaveCategory(cat);
        }
        else
        {
            var note = GetNoteById(id, includeBlocks: false) ?? throw new InvalidOperationException("Not bulunamadı.");
            var interval = note.MaintenanceIntervalDays is > 0 ? note.MaintenanceIntervalDays.Value : 30;
            note.Status = ItemStatus.Completed;
            note.LastCheckedAt = DateTime.Now;
            note.NextCheckAt = DateTime.Today.AddDays(interval);
            SaveNote(note, saveBlocks: false);
        }
    }

    public void MarkMaintenanceNeedsUpdate(string id, bool isCategory)
    {
        if (isCategory)
        {
            var cat = GetCategoryById(id) ?? throw new InvalidOperationException("Kategori bulunamadı.");
            cat.Status = ItemStatus.Maintenance;
            cat.LastCheckedAt = DateTime.Now;
            cat.NextCheckAt = null;
            SaveCategory(cat);
        }
        else
        {
            var note = GetNoteById(id, includeBlocks: false) ?? throw new InvalidOperationException("Not bulunamadı.");
            note.Status = ItemStatus.Maintenance;
            note.LastCheckedAt = DateTime.Now;
            note.NextCheckAt = null;
            SaveNote(note, saveBlocks: false);
        }
    }

    #endregion

    #region Payments & Subscriptions

    public List<PaymentItem> GetAllPayments(bool includeDeleted = false)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = includeDeleted
            ? "SELECT * FROM Payments ORDER BY DueDate ASC;"
            : "SELECT * FROM Payments WHERE DeletedAt IS NULL ORDER BY IsPaid ASC, DueDate ASC;";

        var list = new List<PaymentItem>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadPayment(reader));
        }
        return list;
    }

    public PaymentItem? GetPaymentById(string id)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Payments WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadPayment(reader) : null;
    }

    public PaymentItem SavePayment(PaymentItem payment)
    {
        payment.UpdatedAt = DateTime.Now;
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Payments (
                Id, Title, Amount, Currency, DueDate, Recurrence, CategoryTag, Notes,
                IsPaid, LastPaidAt, NotifyDaysBefore, CreatedAt, UpdatedAt, DeletedAt
            ) VALUES (
                $id, $title, $amount, $currency, $dueDate, $recurrence, $tag, $notes,
                $isPaid, $lastPaid, $notifyBefore, $createdAt, $updatedAt, $deletedAt
            )
            ON CONFLICT(Id) DO UPDATE SET
                Title = excluded.Title,
                Amount = excluded.Amount,
                Currency = excluded.Currency,
                DueDate = excluded.DueDate,
                Recurrence = excluded.Recurrence,
                CategoryTag = excluded.CategoryTag,
                Notes = excluded.Notes,
                IsPaid = excluded.IsPaid,
                LastPaidAt = excluded.LastPaidAt,
                NotifyDaysBefore = excluded.NotifyDaysBefore,
                UpdatedAt = excluded.UpdatedAt,
                DeletedAt = excluded.DeletedAt;
            """;
        cmd.Parameters.AddWithValue("$id", payment.Id);
        cmd.Parameters.AddWithValue("$title", payment.Title);
        cmd.Parameters.AddWithValue("$amount", (double)payment.Amount);
        cmd.Parameters.AddWithValue("$currency", payment.Currency ?? "TL");
        cmd.Parameters.AddWithValue("$dueDate", ToIso(payment.DueDate.Date));
        cmd.Parameters.AddWithValue("$recurrence", (int)payment.Recurrence);
        cmd.Parameters.AddWithValue("$tag", payment.CategoryTag ?? "Abonelik");
        cmd.Parameters.AddWithValue("$notes", payment.Notes ?? string.Empty);
        cmd.Parameters.AddWithValue("$isPaid", payment.IsPaid ? 1 : 0);
        cmd.Parameters.AddWithValue("$lastPaid", (object?)ToIsoNullable(payment.LastPaidAt) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$notifyBefore", payment.NotifyDaysBefore);
        cmd.Parameters.AddWithValue("$createdAt", ToIso(payment.CreatedAt));
        cmd.Parameters.AddWithValue("$updatedAt", ToIso(payment.UpdatedAt));
        cmd.Parameters.AddWithValue("$deletedAt", (object?)ToIsoNullable(payment.DeletedAt) ?? DBNull.Value);
        cmd.ExecuteNonQuery();

        UpdateSearchIndexForPayment(conn, payment);
        RaiseDataChanged();
        return payment;
    }

    public PaymentItem MarkPaymentPaid(string paymentId)
    {
        var payment = GetPaymentById(paymentId)
            ?? throw new InvalidOperationException("Ödeme kaydı bulunamadı.");

        var paidPeriodDate = payment.DueDate.Date;
        var now = DateTime.Now;

        using var conn = _db.CreateConnection();
        using var histCmd = conn.CreateCommand();
        histCmd.CommandText = """
            INSERT INTO PaymentHistory (Id, PaymentId, PaymentTitle, Amount, Currency, DueDateForPeriod, PaidAt)
            VALUES ($id, $pid, $title, $amount, $currency, $due, $paidAt);
            """;
        histCmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString("N"));
        histCmd.Parameters.AddWithValue("$pid", payment.Id);
        histCmd.Parameters.AddWithValue("$title", payment.Title);
        histCmd.Parameters.AddWithValue("$amount", (double)payment.Amount);
        histCmd.Parameters.AddWithValue("$currency", payment.Currency);
        histCmd.Parameters.AddWithValue("$due", ToIso(paidPeriodDate));
        histCmd.Parameters.AddWithValue("$paidAt", ToIso(now));
        histCmd.ExecuteNonQuery();

        payment.LastPaidAt = now;
        switch (payment.Recurrence)
        {
            case RecurrenceType.Monthly:
                payment.DueDate = payment.DueDate.AddMonths(1);
                payment.IsPaid = false;
                break;
            case RecurrenceType.Yearly:
                payment.DueDate = payment.DueDate.AddYears(1);
                payment.IsPaid = false;
                break;
            default:
                payment.IsPaid = true;
                break;
        }

        return SavePayment(payment);
    }

    public void SoftDeletePayment(string paymentId)
    {
        using var conn = _db.CreateConnection();
        using var tx = conn.BeginTransaction();
        var stamp = ToIso(DateTime.Now);
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Payments SET DeletedAt = $del, UpdatedAt = $del WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$del", stamp);
            cmd.Parameters.AddWithValue("$id", paymentId);
            cmd.ExecuteNonQuery();
        }
        RemoveFromSearchIndex(conn, tx, paymentId, "Payment");
        tx.Commit();
        RaiseDataChanged();
    }

    public List<PaymentHistoryEntry> GetPaymentHistory(int limit = 50)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM PaymentHistory ORDER BY PaidAt DESC LIMIT $lim;";
        cmd.Parameters.AddWithValue("$lim", limit);

        var list = new List<PaymentHistoryEntry>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new PaymentHistoryEntry
            {
                Id = r.GetString(r.GetOrdinal("Id")),
                PaymentId = r.GetString(r.GetOrdinal("PaymentId")),
                PaymentTitle = r.GetString(r.GetOrdinal("PaymentTitle")),
                Amount = (decimal)r.GetDouble(r.GetOrdinal("Amount")),
                Currency = r.GetString(r.GetOrdinal("Currency")),
                DueDateForPeriod = ParseIso(r.GetString(r.GetOrdinal("DueDateForPeriod"))),
                PaidAt = ParseIso(r.GetString(r.GetOrdinal("PaidAt")))
            });
        }
        return list;
    }

    public static (DateTime Start, DateTime End) GetPaymentCycleRange(DateTime referenceDate, int cycleStartDay)
    {
        int day = Math.Clamp(cycleStartDay, 1, 28);
        var refDate = referenceDate.Date;

        if (day == 1)
        {
            var start = new DateTime(refDate.Year, refDate.Month, 1);
            return (start, start.AddMonths(1).AddDays(-1));
        }

        var cycleStart = refDate.Day >= day
            ? new DateTime(refDate.Year, refDate.Month, day)
            : new DateTime(refDate.Year, refDate.Month, day).AddMonths(-1);
        var cycleEnd = cycleStart.AddMonths(1).AddDays(-1);
        return (cycleStart, cycleEnd);
    }

    public (decimal TotalForMonth, decimal RemainingForMonth) GetCurrentMonthPaymentTotals(
        int cycleStartDay = 1,
        DateTime? referenceDate = null)
    {
        var (periodStart, periodEnd) = GetPaymentCycleRange(referenceDate ?? DateTime.Today, cycleStartDay);

        var payments = GetAllPayments(includeDeleted: false);
        var remaining = payments
            .Where(p => !p.IsPaid && p.DueDate.Date <= periodEnd)
            .Sum(p => p.Amount);

        var paidInPeriod = GetPaymentHistory(200)
            .Where(h => h.DueDateForPeriod.Date >= periodStart && h.DueDateForPeriod.Date <= periodEnd)
            .Sum(h => h.Amount);

        return (remaining + paidInPeriod, remaining);
    }

    #endregion

    #region Templates

    public List<NoteTemplate> GetAllTemplates()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Templates ORDER BY SortOrder, Name;";

        var list = new List<NoteTemplate>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new NoteTemplate
            {
                Id = r.GetString(r.GetOrdinal("Id")),
                Name = r.GetString(r.GetOrdinal("Name")),
                Description = r.GetString(r.GetOrdinal("Description")),
                IconKey = r.GetString(r.GetOrdinal("IconKey")),
                ColorHex = r.GetString(r.GetOrdinal("ColorHex")),
                DefaultStatus = (ItemStatus)r.GetInt32(r.GetOrdinal("DefaultStatus")),
                DefaultIsTask = r.GetInt32(r.GetOrdinal("DefaultIsTask")) == 1,
                BlocksJson = r.GetString(r.GetOrdinal("BlocksJson")),
                IsBuiltIn = r.GetInt32(r.GetOrdinal("IsBuiltIn")) == 1,
                SortOrder = r.GetInt32(r.GetOrdinal("SortOrder")),
                CreatedAt = ParseIso(r.GetString(r.GetOrdinal("CreatedAt")))
            });
        }
        return list;
    }

    public NoteTemplate SaveTemplate(NoteTemplate template)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Templates (
                Id, Name, Description, IconKey, ColorHex, DefaultStatus, DefaultIsTask, BlocksJson, IsBuiltIn, SortOrder, CreatedAt
            ) VALUES (
                $id, $name, $desc, $icon, $color, $status, $isTask, $blocks, $builtIn, $order, $created
            )
            ON CONFLICT(Id) DO UPDATE SET
                Name = excluded.Name,
                Description = excluded.Description,
                IconKey = excluded.IconKey,
                ColorHex = excluded.ColorHex,
                DefaultStatus = excluded.DefaultStatus,
                DefaultIsTask = excluded.DefaultIsTask,
                BlocksJson = excluded.BlocksJson,
                SortOrder = excluded.SortOrder;
            """;
        cmd.Parameters.AddWithValue("$id", template.Id);
        cmd.Parameters.AddWithValue("$name", template.Name);
        cmd.Parameters.AddWithValue("$desc", template.Description ?? string.Empty);
        cmd.Parameters.AddWithValue("$icon", template.IconKey ?? "sparkles");
        cmd.Parameters.AddWithValue("$color", template.ColorHex ?? "#F59E0B");
        cmd.Parameters.AddWithValue("$status", (int)template.DefaultStatus);
        cmd.Parameters.AddWithValue("$isTask", template.DefaultIsTask ? 1 : 0);
        cmd.Parameters.AddWithValue("$blocks", template.BlocksJson ?? "[]");
        cmd.Parameters.AddWithValue("$builtIn", template.IsBuiltIn ? 1 : 0);
        cmd.Parameters.AddWithValue("$order", template.SortOrder);
        cmd.Parameters.AddWithValue("$created", ToIso(template.CreatedAt));
        cmd.ExecuteNonQuery();
        RaiseDataChanged();
        return template;
    }

    public void DeleteTemplate(string templateId)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Templates WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", templateId);
        cmd.ExecuteNonQuery();
        RaiseDataChanged();
    }

    public NoteItem BuildDraftNoteFromTemplate(NoteTemplate template, string? categoryId = null, string? customTitle = null)
    {
        var blocks = new List<NoteBlock>();
        try
        {
            var parsed = JsonSerializer.Deserialize<List<NoteBlock>>(template.BlocksJson, JsonOptions);
            if (parsed != null)
            {
                double nextY = 24;
                int z = 1;
                foreach (var b in parsed)
                {
                    b.Id = Guid.NewGuid().ToString("N");
                    foreach (var ci in b.ChecklistItems)
                        ci.Id = Guid.NewGuid().ToString("N");
                    if (b.PosY <= 24 && blocks.Count > 0)
                        b.PosY = nextY;
                    if (b.BlockWidth <= 0)
                        b.BlockWidth = b.Type == BlockType.Checklist ? 400 : 520;
                    b.ZIndex = z++;
                    nextY = Math.Max(nextY, b.PosY) + (b.Type == BlockType.Code ? 200 : 165);
                    blocks.Add(b);
                }
            }
        }
        catch
        {
            blocks.Add(new NoteBlock { Type = BlockType.Text, Content = "", PosX = 24, PosY = 24, BlockWidth = 520, ZIndex = 1 });
        }

        if (blocks.Count == 0)
            blocks.Add(new NoteBlock { Type = BlockType.Text, Content = "", PosX = 24, PosY = 24, BlockWidth = 520, ZIndex = 1 });

        return new NoteItem
        {
            CategoryId = categoryId,
            Title = string.IsNullOrWhiteSpace(customTitle) ? template.Name : customTitle,
            IconKey = template.IconKey,
            ColorHex = template.ColorHex,
            Status = template.DefaultStatus,
            IsTask = template.DefaultIsTask,
            Blocks = blocks
        };
    }

    public NoteItem CreateNoteFromTemplate(NoteTemplate template, string? categoryId = null, string? customTitle = null)
        => SaveNote(BuildDraftNoteFromTemplate(template, categoryId, customTitle), saveBlocks: true);

    public void EnsureBuiltInTemplates()
    {
        if (GetAllTemplates().Count > 0) return;

        var builtIns = new List<NoteTemplate>
        {
            new()
            {
                Id = "tpl-new-project",
                Name = "Yeni Proje Fikri",
                Description = "Özet, kullanılacak teknolojiler ve MVP maddeleri şablonu",
                IconKey = "lightbulb",
                ColorHex = "#F59E0B",
                DefaultStatus = ItemStatus.Idea,
                IsBuiltIn = true,
                SortOrder = 1,
                BlocksJson = JsonSerializer.Serialize(new List<NoteBlock>
                {
                    new() { Type = BlockType.Text, Content = "Proje Özeti:\nBu projenin çözdüğü problem ve temel hedefi..." },
                    new() { Type = BlockType.Text, Content = "Kullanılacak Teknolojiler:\n- C# / WPF / SQLite\n- " },
                    new()
                    {
                        Type = BlockType.Checklist,
                        ChecklistItems = new()
                        {
                            new() { Text = "MVP kapsamını netleştir" },
                            new() { Text = "Temel arayüz taslağını çıkar" },
                            new() { Text = "İlk çalışan prototipi derle" }
                        }
                    }
                }, JsonOptions)
            },
            new()
            {
                Id = "tpl-code-snippet",
                Name = "Yeni Kod Bloğu",
                Description = "Açıklama ve renklendirmeli kopyalanabilir kod arşivi",
                IconKey = "code",
                ColorHex = "#38BDF8",
                DefaultStatus = ItemStatus.None,
                IsBuiltIn = true,
                SortOrder = 2,
                BlocksJson = JsonSerializer.Serialize(new List<NoteBlock>
                {
                    new() { Type = BlockType.Text, Content = "Kullanım amacı ve notlar:" },
                    new() { Type = BlockType.Code, Language = "csharp", Content = "// Fonksiyonunu buraya yapıştır\npublic static void Example()\n{\n    Console.WriteLine(\"Merhaba!\");\n}" }
                }, JsonOptions)
            },
            new()
            {
                Id = "tpl-daily-todo",
                Name = "Günlük Yapılacaklar",
                Description = "Tik atılabilir günlük iş ve takip listesi",
                IconKey = "check-square",
                ColorHex = "#34D399",
                DefaultStatus = ItemStatus.InProgress,
                DefaultIsTask = true,
                IsBuiltIn = true,
                SortOrder = 3,
                BlocksJson = JsonSerializer.Serialize(new List<NoteBlock>
                {
                    new() { Type = BlockType.Text, Content = $"Tarih: {DateTime.Today:dd MMMM yyyy, dddd}" },
                    new()
                    {
                        Type = BlockType.Checklist,
                        ChecklistItems = new()
                        {
                            new() { Text = "Öncelikli görev 1" },
                            new() { Text = "Öncelikli görev 2" },
                            new() { Text = "Gün sonu kısa kontrol" }
                        }
                    }
                }, JsonOptions)
            },
            new()
            {
                Id = "tpl-maintenance",
                Name = "Bakım / Kontrol Görevi",
                Description = "Tamamlanan projeler için periyodik bakım kontrol listesi",
                IconKey = "wrench",
                ColorHex = "#60A5FA",
                DefaultStatus = ItemStatus.Maintenance,
                DefaultIsTask = true,
                IsBuiltIn = true,
                SortOrder = 4,
                BlocksJson = JsonSerializer.Serialize(new List<NoteBlock>
                {
                    new() { Type = BlockType.Text, Content = "Bakım Özeti ve Sürüm Notları:" },
                    new()
                    {
                        Type = BlockType.Checklist,
                        ChecklistItems = new()
                        {
                            new() { Text = "Paket ve bağımlılık güncellemelerini kontrol et" },
                            new() { Text = "Hata kayıtlarını ve performansı incele" },
                            new() { Text = "Yedekleme ve dışa aktarma testi yap" }
                        }
                    }
                }, JsonOptions)
            }
        };

        foreach (var t in builtIns)
            SaveTemplate(t);
    }

    #endregion

    #region Trash (30-Day Retention)

    public List<TrashEntry> GetTrashEntries()
    {
        var list = new List<TrashEntry>();

        foreach (var c in GetAllCategories(includeDeleted: true).Where(x => x.DeletedAt.HasValue))
        {
            list.Add(new TrashEntry
            {
                Id = c.Id,
                EntityType = "Category",
                Title = c.Name,
                IconKey = c.IconKey,
                ColorHex = c.ColorHex,
                DeletedAt = c.DeletedAt!.Value
            });
        }

        foreach (var n in GetAllNotes(includeDeleted: true).Where(x => x.DeletedAt.HasValue))
        {
            list.Add(new TrashEntry
            {
                Id = n.Id,
                EntityType = "Note",
                Title = n.Title,
                IconKey = n.IconKey,
                ColorHex = n.ColorHex,
                DeletedAt = n.DeletedAt!.Value
            });
        }

        foreach (var p in GetAllPayments(includeDeleted: true).Where(x => x.DeletedAt.HasValue))
        {
            list.Add(new TrashEntry
            {
                Id = p.Id,
                EntityType = "Payment",
                Title = $"{p.Title} ({p.FormattedAmount})",
                IconKey = "credit-card",
                ColorHex = "#F59E0B",
                DeletedAt = p.DeletedAt!.Value
            });
        }

        return list.OrderByDescending(x => x.DeletedAt).ToList();
    }

    public int GetTrashCount() => GetTrashEntries().Count;

    public void RestoreTrashEntry(string id, string entityType)
    {
        var now = ToIso(DateTime.Now);

        // Pre-load metadata before opening write transaction to avoid nested connection locks
        CategoryItem? targetCat = null;
        string? resolvedParentId = null;
        string? cascadeDelStamp = null;
        var restoredCatIds = new HashSet<string>();
        NoteItem? targetNote = null;
        string? resolvedNoteCatId = null;

        if (entityType == "Category")
        {
            var allCats = GetAllCategories(includeDeleted: true);
            var catMap = allCats.ToDictionary(c => c.Id);
            if (!catMap.TryGetValue(id, out targetCat)) return;

            resolvedParentId = targetCat.ParentId;
            if (!string.IsNullOrEmpty(resolvedParentId) &&
                (!catMap.TryGetValue(resolvedParentId, out var p) || p.DeletedAt.HasValue))
            {
                resolvedParentId = null;
            }

            restoredCatIds.Add(id);
            if (targetCat.DeletedAt.HasValue)
            {
                cascadeDelStamp = ToIso(targetCat.DeletedAt.Value);
                var sameStampCats = allCats
                    .Where(c => c.DeletedAt.HasValue && ToIso(c.DeletedAt.Value) == cascadeDelStamp)
                    .ToList();
                bool added;
                do
                {
                    added = false;
                    foreach (var dc in sameStampCats)
                    {
                        if (dc.ParentId != null && restoredCatIds.Contains(dc.ParentId) && restoredCatIds.Add(dc.Id))
                            added = true;
                    }
                } while (added);
            }
        }
        else if (entityType == "Note")
        {
            targetNote = GetNoteById(id, includeBlocks: false);
            if (targetNote == null) return;
            resolvedNoteCatId = targetNote.CategoryId;
            if (!string.IsNullOrEmpty(resolvedNoteCatId))
            {
                var cat = GetCategoryById(resolvedNoteCatId);
                if (cat == null || cat.DeletedAt.HasValue)
                    resolvedNoteCatId = null;
            }
        }

        using (var conn = _db.CreateConnection())
        using (var tx = conn.BeginTransaction())
        {
            if (entityType == "Category" && targetCat != null)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "UPDATE Categories SET DeletedAt = NULL, ParentId = $pid, UpdatedAt = $now WHERE Id = $id;";
                    cmd.Parameters.AddWithValue("$pid", (object?)resolvedParentId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$now", now);
                    cmd.Parameters.AddWithValue("$id", id);
                    cmd.ExecuteNonQuery();
                }

                foreach (var cid in restoredCatIds)
                {
                    using var c1 = conn.CreateCommand();
                    c1.Transaction = tx;
                    c1.CommandText = "UPDATE Categories SET DeletedAt = NULL, UpdatedAt = $now WHERE Id = $cid;";
                    c1.Parameters.AddWithValue("$now", now);
                    c1.Parameters.AddWithValue("$cid", cid);
                    c1.ExecuteNonQuery();

                    if (cascadeDelStamp != null)
                    {
                        using var c2 = conn.CreateCommand();
                        c2.Transaction = tx;
                        c2.CommandText = "UPDATE Notes SET DeletedAt = NULL, UpdatedAt = $now WHERE CategoryId = $cid AND DeletedAt = $del;";
                        c2.Parameters.AddWithValue("$now", now);
                        c2.Parameters.AddWithValue("$cid", cid);
                        c2.Parameters.AddWithValue("$del", cascadeDelStamp);
                        c2.ExecuteNonQuery();
                    }
                }
            }
            else if (entityType == "Note" && targetNote != null)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE Notes SET DeletedAt = NULL, CategoryId = $cid, UpdatedAt = $now WHERE Id = $id;";
                cmd.Parameters.AddWithValue("$cid", (object?)resolvedNoteCatId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$now", now);
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            else if (entityType == "Payment")
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE Payments SET DeletedAt = NULL, UpdatedAt = $now WHERE Id = $id;";
                cmd.Parameters.AddWithValue("$now", now);
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
        }

        RebuildSearchIndex();
        RaiseDataChanged();
    }

    public void PermanentDeleteTrashEntry(string id, string entityType)
    {
        using var conn = _db.CreateConnection();
        using var tx = conn.BeginTransaction();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = entityType switch
            {
                "Category" => "DELETE FROM Categories WHERE Id = $id;",
                "Note" => "DELETE FROM Notes WHERE Id = $id;",
                "Payment" => "DELETE FROM Payments WHERE Id = $id;",
                _ => throw new ArgumentOutOfRangeException(nameof(entityType))
            };
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
        RemoveFromSearchIndex(conn, tx, id, entityType);
        tx.Commit();
        RaiseDataChanged();
    }

    public void EmptyTrash()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DELETE FROM Notes WHERE DeletedAt IS NOT NULL;
            DELETE FROM Categories WHERE DeletedAt IS NOT NULL;
            DELETE FROM Payments WHERE DeletedAt IS NOT NULL;
            """;
        cmd.ExecuteNonQuery();
        RebuildSearchIndex();
        RaiseDataChanged();
    }

    public int PurgeExpiredTrash(int retentionDays = TrashRetentionDays)
    {
        var cutoff = ToIso(DateTime.Now.AddDays(-retentionDays));
        using var conn = _db.CreateConnection();
        int count = 0;

        foreach (var table in new[] { "Notes", "Categories", "Payments" })
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"DELETE FROM {table} WHERE DeletedAt IS NOT NULL AND DeletedAt <= $cutoff;";
            cmd.Parameters.AddWithValue("$cutoff", cutoff);
            count += cmd.ExecuteNonQuery();
        }

        if (count > 0) RaiseDataChanged();
        return count;
    }

    #endregion

    #region Global Search (FTS5 + Fallback)

    public void RebuildSearchIndex()
    {
        using var conn = _db.CreateConnection();
        using var tx = conn.BeginTransaction();
        using (var clear = conn.CreateCommand())
        {
            clear.Transaction = tx;
            clear.CommandText = "DELETE FROM SearchIndex;";
            clear.ExecuteNonQuery();
        }

        var blocksByNote = LoadAllBlocks(conn, tx);

        using (var catCmd = conn.CreateCommand())
        {
            catCmd.Transaction = tx;
            catCmd.CommandText = "SELECT * FROM Categories WHERE DeletedAt IS NULL;";
            using var r = catCmd.ExecuteReader();
            var cats = new List<CategoryItem>();
            while (r.Read()) cats.Add(ReadCategory(r));
            foreach (var c in cats)
                UpdateSearchIndexForCategory(conn, c, tx);
        }

        using (var noteCmd = conn.CreateCommand())
        {
            noteCmd.Transaction = tx;
            noteCmd.CommandText = "SELECT * FROM Notes WHERE DeletedAt IS NULL;";
            using var r = noteCmd.ExecuteReader();
            var notes = new List<NoteItem>();
            while (r.Read())
            {
                var n = ReadNote(r);
                if (blocksByNote.TryGetValue(n.Id, out var bl)) n.Blocks = bl;
                notes.Add(n);
            }
            foreach (var n in notes)
                UpdateSearchIndexForNote(conn, tx, n);
        }

        using (var payCmd = conn.CreateCommand())
        {
            payCmd.Transaction = tx;
            payCmd.CommandText = "SELECT * FROM Payments WHERE DeletedAt IS NULL;";
            using var r = payCmd.ExecuteReader();
            var pays = new List<PaymentItem>();
            while (r.Read()) pays.Add(ReadPayment(r));
            foreach (var p in pays)
                UpdateSearchIndexForPayment(conn, p, tx);
        }

        tx.Commit();
    }

    public List<SearchResultItem> SearchAll(string rawQuery, int maxResults = 30)
    {
        var query = (rawQuery ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(query)) return new();

        var results = new List<SearchResultItem>();
        var seen = new HashSet<string>();

        var categories = GetAllCategories().ToDictionary(c => c.Id);
        var notes = GetAllNotes(includeBlocks: true).ToDictionary(n => n.Id);
        var payments = GetAllPayments().ToDictionary(p => p.Id);

        // 1. Try FTS5 prefix search
        var ftsQuery = BuildFtsQuery(query);
        if (!string.IsNullOrEmpty(ftsQuery))
        {
            try
            {
                using var conn = _db.CreateConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    SELECT EntityId, EntityType, snippet(SearchIndex, 3, '[', ']', '...', 12) AS Snip
                    FROM SearchIndex
                    WHERE SearchIndex MATCH $q
                    ORDER BY bm25(SearchIndex)
                    LIMIT $lim;
                    """;
                cmd.Parameters.AddWithValue("$q", ftsQuery);
                cmd.Parameters.AddWithValue("$lim", maxResults);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var eid = r.GetString(0);
                    var etype = r.GetString(1);
                    var snip = r.IsDBNull(2) ? string.Empty : r.GetString(2);
                    if (!seen.Add($"{etype}:{eid}")) continue;

                    var item = MaterializeSearchResult(eid, etype, snip, categories, notes, payments);
                    if (item != null) results.Add(item);
                }
            }
            catch
            {
                // Fallback below handles special characters
            }
        }

        // 2. Fallback substring match for symbols / Turkish case nuances (e.g. C#, Ctrl+V)
        var cmp = StringComparison.CurrentCultureIgnoreCase;
        foreach (var cat in categories.Values)
        {
            if (results.Count >= maxResults) break;
            if (!seen.Contains($"Category:{cat.Id}") && cat.Name.Contains(query, cmp))
            {
                seen.Add($"Category:{cat.Id}");
                results.Add(new SearchResultItem
                {
                    Id = cat.Id,
                    EntityType = "Category",
                    Title = cat.Name,
                    Subtitle = BuildCategoryPath(cat.Id, categories),
                    IconKey = cat.IconKey,
                    ColorHex = cat.ColorHex,
                    Status = cat.Status
                });
            }
        }

        foreach (var note in notes.Values)
        {
            if (results.Count >= maxResults) break;
            if (seen.Contains($"Note:{note.Id}")) continue;
            var body = ExtractNotePlainText(note);
            if (note.Title.Contains(query, cmp) || body.Contains(query, cmp))
            {
                seen.Add($"Note:{note.Id}");
                results.Add(new SearchResultItem
                {
                    Id = note.Id,
                    EntityType = "Note",
                    Title = note.Title,
                    Subtitle = note.CategoryId != null && categories.ContainsKey(note.CategoryId)
                        ? BuildCategoryPath(note.CategoryId, categories)
                        : "Kategorisiz Not",
                    Snippet = CreateFallbackSnippet(body, query),
                    IconKey = note.IconKey,
                    ColorHex = note.ColorHex,
                    Status = note.Status
                });
            }
        }

        foreach (var pay in payments.Values)
        {
            if (results.Count >= maxResults) break;
            if (seen.Contains($"Payment:{pay.Id}")) continue;
            if (pay.Title.Contains(query, cmp) || pay.CategoryTag.Contains(query, cmp) || pay.Notes.Contains(query, cmp))
            {
                seen.Add($"Payment:{pay.Id}");
                results.Add(new SearchResultItem
                {
                    Id = pay.Id,
                    EntityType = "Payment",
                    Title = pay.Title,
                    Subtitle = $"Ödeme • {pay.FormattedAmount} • {pay.DueDate:dd.MM.yyyy}",
                    Snippet = pay.Notes,
                    IconKey = "credit-card",
                    ColorHex = "#F59E0B"
                });
            }
        }

        return results.Take(maxResults).ToList();
    }

    private static SearchResultItem? MaterializeSearchResult(
        string eid,
        string etype,
        string snippet,
        Dictionary<string, CategoryItem> categories,
        Dictionary<string, NoteItem> notes,
        Dictionary<string, PaymentItem> payments)
    {
        if (etype == "Category" && categories.TryGetValue(eid, out var cat))
        {
            return new SearchResultItem
            {
                Id = cat.Id,
                EntityType = "Category",
                Title = cat.Name,
                Subtitle = BuildCategoryPath(cat.Id, categories),
                IconKey = cat.IconKey,
                ColorHex = cat.ColorHex,
                Status = cat.Status
            };
        }
        if (etype == "Note" && notes.TryGetValue(eid, out var note))
        {
            return new SearchResultItem
            {
                Id = note.Id,
                EntityType = "Note",
                Title = note.Title,
                Subtitle = note.CategoryId != null && categories.ContainsKey(note.CategoryId)
                    ? BuildCategoryPath(note.CategoryId, categories)
                    : "Kategorisiz Not",
                Snippet = snippet,
                IconKey = note.IconKey,
                ColorHex = note.ColorHex,
                Status = note.Status
            };
        }
        if (etype == "Payment" && payments.TryGetValue(eid, out var pay))
        {
            return new SearchResultItem
            {
                Id = pay.Id,
                EntityType = "Payment",
                Title = pay.Title,
                Subtitle = $"Ödeme • {pay.FormattedAmount} • {pay.DueDate:dd.MM.yyyy}",
                Snippet = snippet,
                IconKey = "credit-card",
                ColorHex = "#F59E0B"
            };
        }
        return null;
    }

    public static string BuildCategoryPath(string categoryId, Dictionary<string, CategoryItem> categories)
    {
        var parts = new Stack<string>();
        var current = categoryId;
        var guard = new HashSet<string>();
        while (!string.IsNullOrEmpty(current) && categories.TryGetValue(current, out var cat))
        {
            if (!guard.Add(current)) break;
            parts.Push(cat.Name);
            current = cat.ParentId;
        }
        return string.Join(" / ", parts);
    }

    private static string BuildFtsQuery(string query)
    {
        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => new string(t.Where(char.IsLetterOrDigit).ToArray()))
            .Where(t => t.Length > 0)
            .Select(t => $"{t}*");
        return string.Join(" ", tokens);
    }

    private static string CreateFallbackSnippet(string body, string query)
    {
        if (string.IsNullOrWhiteSpace(body)) return string.Empty;
        var idx = body.IndexOf(query, StringComparison.CurrentCultureIgnoreCase);
        if (idx < 0) return body.Length > 90 ? body[..90].Replace('\n', ' ') + "..." : body.Replace('\n', ' ');
        var start = Math.Max(0, idx - 25);
        var len = Math.Min(body.Length - start, 95);
        var part = body.Substring(start, len).Replace('\r', ' ').Replace('\n', ' ');
        return (start > 0 ? "..." : "") + part + (start + len < body.Length ? "..." : "");
    }

    private static string ExtractNotePlainText(NoteItem note)
    {
        var sb = new StringBuilder();
        foreach (var b in note.Blocks)
        {
            if (!string.IsNullOrWhiteSpace(b.Content))
                sb.AppendLine(b.Content);
            if (b.ChecklistItems != null)
            {
                foreach (var ci in b.ChecklistItems)
                {
                    if (!string.IsNullOrWhiteSpace(ci.Text))
                        sb.AppendLine(ci.Text);
                }
            }
            if (!string.IsNullOrWhiteSpace(b.ImageCaption))
                sb.AppendLine(b.ImageCaption);
        }
        return sb.ToString();
    }

    private static void UpdateSearchIndexForCategory(SqliteConnection conn, CategoryItem cat, SqliteTransaction? tx = null)
    {
        RemoveFromSearchIndex(conn, tx, cat.Id, "Category");
        if (cat.DeletedAt.HasValue) return;
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO SearchIndex (EntityId, EntityType, Title, Body) VALUES ($id, 'Category', $t, $b);";
        cmd.Parameters.AddWithValue("$id", cat.Id);
        cmd.Parameters.AddWithValue("$t", cat.Name);
        cmd.Parameters.AddWithValue("$b", cat.Status.ToDisplayName());
        cmd.ExecuteNonQuery();
    }

    private static void UpdateSearchIndexForNote(SqliteConnection conn, SqliteTransaction? tx, NoteItem note)
    {
        RemoveFromSearchIndex(conn, tx, note.Id, "Note");
        if (note.DeletedAt.HasValue) return;
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO SearchIndex (EntityId, EntityType, Title, Body) VALUES ($id, 'Note', $t, $b);";
        cmd.Parameters.AddWithValue("$id", note.Id);
        cmd.Parameters.AddWithValue("$t", note.Title);
        cmd.Parameters.AddWithValue("$b", ExtractNotePlainText(note));
        cmd.ExecuteNonQuery();
    }

    private static void UpdateSearchIndexForPayment(SqliteConnection conn, PaymentItem pay, SqliteTransaction? tx = null)
    {
        RemoveFromSearchIndex(conn, tx, pay.Id, "Payment");
        if (pay.DeletedAt.HasValue) return;
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO SearchIndex (EntityId, EntityType, Title, Body) VALUES ($id, 'Payment', $t, $b);";
        cmd.Parameters.AddWithValue("$id", pay.Id);
        cmd.Parameters.AddWithValue("$t", pay.Title);
        cmd.Parameters.AddWithValue("$b", $"{pay.CategoryTag} {pay.Notes} {pay.Amount} {pay.Currency}");
        cmd.ExecuteNonQuery();
    }

    private static void RemoveFromSearchIndex(SqliteConnection conn, SqliteTransaction? tx, string id, string entityType)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM SearchIndex WHERE EntityId = $id AND EntityType = $et;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$et", entityType);
        cmd.ExecuteNonQuery();
    }

    #endregion

    #region Notification Log

    public bool HasNotificationBeenSentToday(string key)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT SentDate FROM NotificationLog WHERE NotificationKey = $k;";
        cmd.Parameters.AddWithValue("$k", key);
        var val = cmd.ExecuteScalar() as string;
        return val == DateTime.Today.ToString("yyyy-MM-dd");
    }

    public void MarkNotificationSentToday(string key)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO NotificationLog (NotificationKey, SentDate) VALUES ($k, $d)
            ON CONFLICT(NotificationKey) DO UPDATE SET SentDate = excluded.SentDate;
            """;
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$d", DateTime.Today.ToString("yyyy-MM-dd"));
        cmd.ExecuteNonQuery();
    }

    #endregion

    #region First-Run Seed Data (Starter Categories Only)

    public void SeedInitialDemoData()
    {
        EnsureBuiltInTemplates();
        if (GetAllCategories(includeDeleted: true).Count > 0 || GetAllNotes(includeDeleted: true).Count > 0)
            return;

        // Clean starter categories only — user creates their own notes, tasks, and payments
        SaveCategory(new CategoryItem { Name = "Mobil Projeler", IconKey = "smartphone", ColorHex = "#F59E0B", SortOrder = 1 });
        SaveCategory(new CategoryItem { Name = "Masaüstü Araçlar", IconKey = "monitor", ColorHex = "#60A5FA", SortOrder = 2 });
        SaveCategory(new CategoryItem { Name = "Kod Parçacıkları", IconKey = "code", ColorHex = "#38BDF8", SortOrder = 3 });
        SaveCategory(new CategoryItem { Name = "Ev & Tamir", IconKey = "wrench", ColorHex = "#34D399", SortOrder = 4 });
        SaveCategory(new CategoryItem { Name = "Market Listesi", IconKey = "shopping-cart", ColorHex = "#F472B6", SortOrder = 5 });
    }

    #endregion

    #region Private SQL Helpers

    private static List<NoteBlock> GetBlocksForNote(SqliteConnection conn, string noteId, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT * FROM NoteBlocks WHERE NoteId = $nid ORDER BY SortOrder;";
        cmd.Parameters.AddWithValue("$nid", noteId);
        var list = new List<NoteBlock>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(ReadBlock(r));
        }
        return list;
    }

    private static Dictionary<string, List<NoteBlock>> LoadAllBlocks(SqliteConnection conn, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT * FROM NoteBlocks ORDER BY NoteId, SortOrder;";
        var map = new Dictionary<string, List<NoteBlock>>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var b = ReadBlock(r);
            if (!map.TryGetValue(b.NoteId, out var list))
            {
                list = new List<NoteBlock>();
                map[b.NoteId] = list;
            }
            list.Add(b);
        }
        return map;
    }

    private static CategoryItem ReadCategory(SqliteDataReader r) => new()
    {
        Id = r.GetString(r.GetOrdinal("Id")),
        ParentId = r.IsDBNull(r.GetOrdinal("ParentId")) ? null : r.GetString(r.GetOrdinal("ParentId")),
        Name = r.GetString(r.GetOrdinal("Name")),
        IconKey = r.GetString(r.GetOrdinal("IconKey")),
        ColorHex = r.GetString(r.GetOrdinal("ColorHex")),
        Status = (ItemStatus)r.GetInt32(r.GetOrdinal("Status")),
        IsPinned = r.GetInt32(r.GetOrdinal("IsPinned")) == 1,
        SortOrder = r.GetInt32(r.GetOrdinal("SortOrder")),
        ViewMode = (CategoryViewMode)r.GetInt32(r.GetOrdinal("ViewMode")),
        DueDate = ParseIsoNullable(r, "DueDate"),
        MaintenanceIntervalDays = r.IsDBNull(r.GetOrdinal("MaintenanceIntervalDays")) ? null : r.GetInt32(r.GetOrdinal("MaintenanceIntervalDays")),
        LastCheckedAt = ParseIsoNullable(r, "LastCheckedAt"),
        NextCheckAt = ParseIsoNullable(r, "NextCheckAt"),
        CreatedAt = ParseIso(r.GetString(r.GetOrdinal("CreatedAt"))),
        UpdatedAt = ParseIso(r.GetString(r.GetOrdinal("UpdatedAt"))),
        DeletedAt = ParseIsoNullable(r, "DeletedAt")
    };

    private static NoteItem ReadNote(SqliteDataReader r) => new()
    {
        Id = r.GetString(r.GetOrdinal("Id")),
        CategoryId = r.IsDBNull(r.GetOrdinal("CategoryId")) ? null : r.GetString(r.GetOrdinal("CategoryId")),
        Title = r.GetString(r.GetOrdinal("Title")),
        IconKey = r.GetString(r.GetOrdinal("IconKey")),
        ColorHex = r.GetString(r.GetOrdinal("ColorHex")),
        Status = (ItemStatus)r.GetInt32(r.GetOrdinal("Status")),
        IsTask = r.GetInt32(r.GetOrdinal("IsTask")) == 1,
        IsTaskCompleted = r.GetInt32(r.GetOrdinal("IsTaskCompleted")) == 1,
        IsPinned = r.GetInt32(r.GetOrdinal("IsPinned")) == 1,
        SortOrder = r.GetInt32(r.GetOrdinal("SortOrder")),
        DueDate = ParseIsoNullable(r, "DueDate"),
        MaintenanceIntervalDays = r.IsDBNull(r.GetOrdinal("MaintenanceIntervalDays")) ? null : r.GetInt32(r.GetOrdinal("MaintenanceIntervalDays")),
        LastCheckedAt = ParseIsoNullable(r, "LastCheckedAt"),
        NextCheckAt = ParseIsoNullable(r, "NextCheckAt"),
        CreatedAt = ParseIso(r.GetString(r.GetOrdinal("CreatedAt"))),
        UpdatedAt = ParseIso(r.GetString(r.GetOrdinal("UpdatedAt"))),
        DeletedAt = ParseIsoNullable(r, "DeletedAt")
    };

    private static NoteBlock ReadBlock(SqliteDataReader r)
    {
        var checkJson = r.GetString(r.GetOrdinal("ChecklistJson"));
        List<ChecklistEntry> items;
        try
        {
            items = JsonSerializer.Deserialize<List<ChecklistEntry>>(checkJson, JsonOptions) ?? new();
        }
        catch
        {
            items = new();
        }

        return new NoteBlock
        {
            Id = r.GetString(r.GetOrdinal("Id")),
            NoteId = r.GetString(r.GetOrdinal("NoteId")),
            Type = (BlockType)r.GetInt32(r.GetOrdinal("Type")),
            SortOrder = r.GetInt32(r.GetOrdinal("SortOrder")),
            Content = r.GetString(r.GetOrdinal("Content")),
            Language = r.GetString(r.GetOrdinal("Language")),
            ImageRelativePath = r.GetString(r.GetOrdinal("ImageRelativePath")),
            ImageCaption = r.GetString(r.GetOrdinal("ImageCaption")),
            ChecklistItems = items,
            PosX = r.GetDouble(r.GetOrdinal("PosX")),
            PosY = r.GetDouble(r.GetOrdinal("PosY")),
            BlockWidth = r.GetDouble(r.GetOrdinal("BlockWidth")),
            BlockHeight = r.GetDouble(r.GetOrdinal("BlockHeight")),
            ZIndex = r.GetInt32(r.GetOrdinal("ZIndex"))
        };
    }

    private static PaymentItem ReadPayment(SqliteDataReader r) => new()
    {
        Id = r.GetString(r.GetOrdinal("Id")),
        Title = r.GetString(r.GetOrdinal("Title")),
        Amount = (decimal)r.GetDouble(r.GetOrdinal("Amount")),
        Currency = r.GetString(r.GetOrdinal("Currency")),
        DueDate = ParseIso(r.GetString(r.GetOrdinal("DueDate"))),
        Recurrence = (RecurrenceType)r.GetInt32(r.GetOrdinal("Recurrence")),
        CategoryTag = r.GetString(r.GetOrdinal("CategoryTag")),
        Notes = r.GetString(r.GetOrdinal("Notes")),
        IsPaid = r.GetInt32(r.GetOrdinal("IsPaid")) == 1,
        LastPaidAt = ParseIsoNullable(r, "LastPaidAt"),
        NotifyDaysBefore = r.GetInt32(r.GetOrdinal("NotifyDaysBefore")),
        CreatedAt = ParseIso(r.GetString(r.GetOrdinal("CreatedAt"))),
        UpdatedAt = ParseIso(r.GetString(r.GetOrdinal("UpdatedAt"))),
        DeletedAt = ParseIsoNullable(r, "DeletedAt")
    };

    private static void BindCategoryParams(SqliteCommand cmd, CategoryItem c)
    {
        cmd.Parameters.AddWithValue("$id", c.Id);
        cmd.Parameters.AddWithValue("$parentId", (object?)c.ParentId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$name", c.Name);
        cmd.Parameters.AddWithValue("$iconKey", c.IconKey ?? "folder");
        cmd.Parameters.AddWithValue("$colorHex", c.ColorHex ?? "#F59E0B");
        cmd.Parameters.AddWithValue("$status", (int)c.Status);
        cmd.Parameters.AddWithValue("$isPinned", c.IsPinned ? 1 : 0);
        cmd.Parameters.AddWithValue("$sortOrder", c.SortOrder);
        cmd.Parameters.AddWithValue("$viewMode", (int)c.ViewMode);
        cmd.Parameters.AddWithValue("$dueDate", (object?)ToIsoNullable(c.DueDate) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$maintDays", (object?)c.MaintenanceIntervalDays ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$lastChecked", (object?)ToIsoNullable(c.LastCheckedAt) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$nextCheck", (object?)ToIsoNullable(c.NextCheckAt) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$createdAt", ToIso(c.CreatedAt));
        cmd.Parameters.AddWithValue("$updatedAt", ToIso(c.UpdatedAt));
        cmd.Parameters.AddWithValue("$deletedAt", (object?)ToIsoNullable(c.DeletedAt) ?? DBNull.Value);
    }

    private static void BindNoteParams(SqliteCommand cmd, NoteItem n)
    {
        cmd.Parameters.AddWithValue("$id", n.Id);
        cmd.Parameters.AddWithValue("$catId", (object?)n.CategoryId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$title", n.Title);
        cmd.Parameters.AddWithValue("$iconKey", n.IconKey ?? "file-text");
        cmd.Parameters.AddWithValue("$colorHex", n.ColorHex ?? "#94A3B8");
        cmd.Parameters.AddWithValue("$status", (int)n.Status);
        cmd.Parameters.AddWithValue("$isTask", n.IsTask ? 1 : 0);
        cmd.Parameters.AddWithValue("$isTaskCompleted", n.IsTaskCompleted ? 1 : 0);
        cmd.Parameters.AddWithValue("$isPinned", n.IsPinned ? 1 : 0);
        cmd.Parameters.AddWithValue("$sortOrder", n.SortOrder);
        cmd.Parameters.AddWithValue("$dueDate", (object?)ToIsoNullable(n.DueDate) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$maintDays", (object?)n.MaintenanceIntervalDays ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$lastChecked", (object?)ToIsoNullable(n.LastCheckedAt) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$nextCheck", (object?)ToIsoNullable(n.NextCheckAt) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$createdAt", ToIso(n.CreatedAt));
        cmd.Parameters.AddWithValue("$updatedAt", ToIso(n.UpdatedAt));
        cmd.Parameters.AddWithValue("$deletedAt", (object?)ToIsoNullable(n.DeletedAt) ?? DBNull.Value);
    }

    private static string ToIso(DateTime dt) => dt.ToString("O", CultureInfo.InvariantCulture);
    private static string? ToIsoNullable(DateTime? dt) => dt.HasValue ? ToIso(dt.Value) : null;
    private static DateTime ParseIso(string s) => DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
    private static DateTime? ParseIsoNullable(SqliteDataReader r, string col)
    {
        var ord = r.GetOrdinal(col);
        return r.IsDBNull(ord) ? null : ParseIso(r.GetString(ord));
    }

    #endregion
}
