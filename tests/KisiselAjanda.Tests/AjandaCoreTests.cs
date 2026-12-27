using System.IO;
using KisiselAjanda.Data;
using KisiselAjanda.Models;
using KisiselAjanda.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KisiselAjanda.Tests;

public class AjandaCoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly AppPaths _paths;
    private readonly DatabaseContext _db;
    private readonly AjandaRepository _repo;

    public AjandaCoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "KisiselAjandaTests_" + Guid.NewGuid().ToString("N"));
        _paths = new AppPaths(_tempDir);
        _db = new DatabaseContext(_paths);
        _db.Initialize();
        _repo = new AjandaRepository(_db);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void CategoryDepth_EnforcesMaximumFourLevels_OnCreateAndMove()
    {
        var l1 = _repo.SaveCategory(new CategoryItem { Name = "Seviye 1" });
        var l2 = _repo.SaveCategory(new CategoryItem { Name = "Seviye 2", ParentId = l1.Id });
        var l3 = _repo.SaveCategory(new CategoryItem { Name = "Seviye 3", ParentId = l2.Id });
        var l4 = _repo.SaveCategory(new CategoryItem { Name = "Seviye 4", ParentId = l3.Id });

        Assert.Equal(4, _repo.GetCategoryDepth(l4.Id));

        // 5th level must throw
        Assert.Throws<InvalidOperationException>(() =>
            _repo.SaveCategory(new CategoryItem { Name = "Seviye 5", ParentId = l4.Id }));

        // Moving a 2-level subtree under level 3 (3 + 2 = 5) must throw
        var subRoot = _repo.SaveCategory(new CategoryItem { Name = "Alt Kök" });
        _repo.SaveCategory(new CategoryItem { Name = "Alt Çocuk", ParentId = subRoot.Id });
        Assert.Throws<InvalidOperationException>(() => _repo.MoveCategory(subRoot.Id, l3.Id));

        // Moving into own descendant must throw
        Assert.Throws<InvalidOperationException>(() => _repo.MoveCategory(l1.Id, l2.Id));

        // Valid move under level 2 (2 + 2 = 4) must succeed
        _repo.MoveCategory(subRoot.Id, l2.Id);
        Assert.Equal(3, _repo.GetCategoryDepth(subRoot.Id));
    }

    [Fact]
    public void NotesAndBlocks_PersistAndSearchWithFts5AndTurkishCharacters()
    {
        var cat = _repo.SaveCategory(new CategoryItem { Name = "Yazılım Projeleri" });
        var note = _repo.SaveNote(new NoteItem
        {
            CategoryId = cat.Id,
            Title = "İstilacı Düşman Dalga Algoritması",
            Status = ItemStatus.InProgress,
            IsTask = true,
            Blocks = new()
            {
                new() { Type = BlockType.Text, Content = "Özel optimizasyon notları burada." },
                new()
                {
                    Type = BlockType.Checklist,
                    ChecklistItems = new()
                    {
                        new() { Text = "Çarpışma kutusunu iyileştir", IsChecked = true },
                        new() { Text = "Ses efektlerini bağla", IsChecked = false }
                    }
                },
                new() { Type = BlockType.Code, Language = "csharp", Content = "public int CalculateWaveSpeed(int w) => w * 42;" },
                new() { Type = BlockType.Image, ImageRelativePath = "Media/sample.png", ImageCaption = "Ekran Görüntüsü" }
            }
        });

        var reloaded = _repo.GetNoteById(note.Id, includeBlocks: true);
        Assert.NotNull(reloaded);
        Assert.Equal(4, reloaded!.Blocks.Count);
        Assert.Equal("csharp", reloaded.Blocks[2].Language);
        Assert.True(reloaded.Blocks[1].ChecklistItems[0].IsChecked);

        // Search inside code block
        var codeHits = _repo.SearchAll("CalculateWaveSpeed");
        Assert.Contains(codeHits, r => r.EntityType == "Note" && r.Id == note.Id);

        // Search Turkish word in checklist
        var trHits = _repo.SearchAll("Çarpışma");
        Assert.Contains(trHits, r => r.EntityType == "Note" && r.Id == note.Id);
    }

    [Fact]
    public void StatusPriority_FollowsExactPrdOrder()
    {
        var expected = new[]
        {
            ItemStatus.InProgress,
            ItemStatus.Maintenance,
            ItemStatus.Idea,
            ItemStatus.Deferred,
            ItemStatus.Completed,
            ItemStatus.Cancelled,
            ItemStatus.None
        };

        var sorted = Enum.GetValues<ItemStatus>().OrderBy(s => s.GetSortPriority()).ToArray();
        Assert.Equal(expected, sorted);
    }

    [Fact]
    public void MaintenanceWorkflow_UpToDateAndNeedsUpdateActionsWorkCorrectly()
    {
        var projA = _repo.SaveCategory(new CategoryItem
        {
            Name = "TamgaApp",
            Status = ItemStatus.Completed,
            MaintenanceIntervalDays = 30,
            NextCheckAt = DateTime.Today.AddDays(-1)
        });

        var projB = _repo.SaveNote(new NoteItem
        {
            Title = "DinamikAda",
            Status = ItemStatus.Completed,
            MaintenanceIntervalDays = 90,
            NextCheckAt = DateTime.Today
        });

        var due = _repo.GetMaintenanceDueItems();
        Assert.Equal(2, due.Count);

        // Mark A up to date -> stays Completed, rescheduled +30 days
        _repo.MarkMaintenanceUpToDate(projA.Id, isCategory: true);
        var updatedA = _repo.GetCategoryById(projA.Id)!;
        Assert.Equal(ItemStatus.Completed, updatedA.Status);
        Assert.Equal(DateTime.Today.AddDays(30), updatedA.NextCheckAt!.Value.Date);

        // Mark B needs update -> becomes Maintenance, NextCheckAt cleared
        _repo.MarkMaintenanceNeedsUpdate(projB.Id, isCategory: false);
        var updatedB = _repo.GetNoteById(projB.Id, false)!;
        Assert.Equal(ItemStatus.Maintenance, updatedB.Status);
        Assert.Null(updatedB.NextCheckAt);

        Assert.Empty(_repo.GetMaintenanceDueItems());
    }

    [Fact]
    public void Payments_MarkPaid_AdvancesRecurringAndCompletesOneTime()
    {
        var dueDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, Math.Min(15, DateTime.DaysInMonth(DateTime.Today.Year, DateTime.Today.Month)));
        var monthly = _repo.SavePayment(new PaymentItem
        {
            Title = "Fiber İnternet",
            Amount = 320,
            DueDate = dueDate,
            Recurrence = RecurrenceType.Monthly
        });
        var yearly = _repo.SavePayment(new PaymentItem
        {
            Title = "Domain Yenileme",
            Amount = 500,
            DueDate = dueDate,
            Recurrence = RecurrenceType.Yearly
        });
        var oneTime = _repo.SavePayment(new PaymentItem
        {
            Title = "Tamir Masrafı",
            Amount = 180,
            DueDate = dueDate,
            Recurrence = RecurrenceType.OneTime
        });

        var afterMonthly = _repo.MarkPaymentPaid(monthly.Id);
        Assert.False(afterMonthly.IsPaid);
        Assert.Equal(dueDate.AddMonths(1), afterMonthly.DueDate.Date);

        var afterYearly = _repo.MarkPaymentPaid(yearly.Id);
        Assert.False(afterYearly.IsPaid);
        Assert.Equal(dueDate.AddYears(1), afterYearly.DueDate.Date);

        var afterOneTime = _repo.MarkPaymentPaid(oneTime.Id);
        Assert.True(afterOneTime.IsPaid);

        Assert.Equal(3, _repo.GetPaymentHistory().Count);
        var (monthTotal, monthRemaining) = _repo.GetCurrentMonthPaymentTotals();
        Assert.Equal(1000, monthTotal);
        Assert.Equal(0, monthRemaining);
    }

    [Fact]
    public void Trash_SoftDeleteRestoreAnd30DayPurge()
    {
        var cat = _repo.SaveCategory(new CategoryItem { Name = "Silinecek Klasör" });
        var note = _repo.SaveNote(new NoteItem { CategoryId = cat.Id, Title = "İçindeki Not" });

        _repo.SoftDeleteCategory(cat.Id);
        Assert.Empty(_repo.GetAllCategories());
        Assert.Empty(_repo.GetAllNotes());
        Assert.Equal(2, _repo.GetTrashCount());

        // Restore category restores note too
        _repo.RestoreTrashEntry(cat.Id, "Category");
        Assert.Single(_repo.GetAllCategories());
        Assert.Single(_repo.GetAllNotes());
        Assert.Equal(0, _repo.GetTrashCount());

        // Expire old trash item (> 30 days)
        var oldNote = _repo.SaveNote(new NoteItem { Title = "Eski Not", DeletedAt = DateTime.Now.AddDays(-35) });
        var recentNote = _repo.SaveNote(new NoteItem { Title = "Yeni Silinen", DeletedAt = DateTime.Now.AddDays(-5) });
        var purged = _repo.PurgeExpiredTrash(30);
        Assert.Equal(1, purged);
        Assert.Null(_repo.GetNoteById(oldNote.Id, false));
        Assert.NotNull(_repo.GetNoteById(recentNote.Id, false));
    }

    [Fact]
    public void TemplatesBackupMarkdownAndSyntaxHighlighter_WorkAsExpected()
    {
        _repo.EnsureBuiltInTemplates();
        var templates = _repo.GetAllTemplates();
        Assert.True(templates.Count >= 4);

        var note = _repo.CreateNoteFromTemplate(templates[0], customTitle: "Test Fikir");
        Assert.Equal("Test Fikir", note.Title);
        Assert.NotEmpty(note.Blocks);

        // Markdown export
        note.Blocks.Add(new NoteBlock { Type = BlockType.Code, Language = "sql", Content = "SELECT * FROM Notes;" });
        var md = MarkdownExportService.ExportNoteToMarkdown(note, "Fikirler");
        Assert.Contains("# Test Fikir", md);
        Assert.Contains("```sql", md);
        Assert.Contains("- [ ] ", md);

        // Local Backup
        var backupSvc = new BackupService(_db, _paths);
        var backupPath = backupSvc.CreateBackup("test_bkp");
        Assert.True(File.Exists(backupPath));
        Assert.True(new FileInfo(backupPath).Length > 0);

        // Syntax highlighter tokenization
        var tokens = SyntaxHighlighter.Tokenize("public int x = 42; // yorum", "csharp");
        Assert.Contains(tokens, t => t.Text == "public" && t.Kind == SyntaxTokenKind.Keyword);
        Assert.Contains(tokens, t => t.Text == "42" && t.Kind == SyntaxTokenKind.Number);
        Assert.Contains(tokens, t => t.Text.StartsWith("//") && t.Kind == SyntaxTokenKind.Comment);

        // Icon catalog — verify EVERY vector icon parses cleanly and stays in 0..26 canvas
        Assert.True(IconCatalog.All.Count >= 40);
        Assert.NotEmpty(IconCatalog.Filter("Yazılım & Teknoloji", "kod"));
        foreach (var icon in IconCatalog.All)
        {
            var geom = IconCatalog.GetGeometry(icon.Key);
            Assert.False(geom.IsEmpty(), $"Icon '{icon.Key}' parsed empty.");
            Assert.True(geom.Bounds.Left >= -2 && geom.Bounds.Top >= -2 && geom.Bounds.Right <= 26 && geom.Bounds.Bottom <= 26,
                $"Icon '{icon.Key}' bounds out of range: {geom.Bounds}");
        }
    }

    [Fact]
    public void WpfUiSmokeTest_AllViewsAndMainWindowInstantiateWithoutXamlErrors()
    {
        Exception? uiEx = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = System.Windows.Application.Current ?? new System.Windows.Application();
                var dict = new System.Windows.ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/KisiselAjanda;component/Themes/DarkTheme.xaml", UriKind.Absolute)
                };
                app.Resources.MergedDictionaries.Add(dict);

                _repo.SeedInitialDemoData();

                // Starter seed should ONLY have 5 clean categories + built-in templates (no fake notes/payments)
                Assert.Equal(5, _repo.GetAllCategories().Count);
                Assert.Empty(_repo.GetAllNotes());
                Assert.Empty(_repo.GetAllPayments());
                Assert.True(_repo.GetAllTemplates().Count >= 4);

                var settingsStore = new SettingsStore(_paths);
                var media = new MediaService(_paths);
                var backup = new BackupService(_db, _paths);
                var notifications = new NotificationService(null);
                var sync = new GoogleDriveSyncService(_paths, backup, settingsStore);

                var mainVm = new ViewModels.MainViewModel(_paths, settingsStore, _repo, media, backup, sync, notifications);
                var win = new MainWindow(mainVm, settingsStore, _repo);
                Assert.NotNull(win);

                // Initially no uncategorized notes -> virtual group should NOT appear
                Assert.DoesNotContain(mainVm.CategoryTree, n => n.IsVirtualGroup);

                // 1) Empty draft test: creating a blank new note and closing it without editing MUST NOT save it
                mainVm.CreateNewNote(null);
                var emptyDraftTab = mainVm.SelectedTab!;
                Assert.Empty(_repo.GetAllNotes());
                Assert.DoesNotContain(mainVm.CategoryTree, n => n.IsVirtualGroup);
                mainVm.CloseTab(emptyDraftTab);
                Assert.Empty(_repo.GetAllNotes());
                Assert.Equal(0, _repo.GetTrashCount());

                // 2) Creating a new note, typing content, and moving/resizing its block in 2D MUST save & persist
                mainVm.CreateNewNote(null);
                var editedNoteVm = (ViewModels.NoteEditorViewModel)mainVm.SelectedTab!.Content;
                editedNoteVm.Blocks[0].Content = "Serbest pano test metni";
                editedNoteVm.Blocks[0].PosX = 640;
                editedNoteVm.Blocks[0].PosY = 320;
                editedNoteVm.Blocks[0].BlockWidth = 380;
                editedNoteVm.Blocks[0].BlockHeight = 240;
                editedNoteVm.Blocks[0].ZIndex = 4;
                editedNoteVm.SaveImmediately();

                var reloaded2d = _repo.GetNoteById(editedNoteVm.NoteId, includeBlocks: true)!;
                Assert.Equal(640, reloaded2d.Blocks[0].PosX);
                Assert.Equal(320, reloaded2d.Blocks[0].PosY);
                Assert.Equal(380, reloaded2d.Blocks[0].BlockWidth);
                Assert.Equal(240, reloaded2d.Blocks[0].BlockHeight);
                Assert.Equal(4, reloaded2d.Blocks[0].ZIndex);

                // 2b) Drag-and-drop a PDF onto a free 2D canvas spot -> creates BlockType.Pdf at drop coordinates
                var droppedPdfPath = Path.Combine(_tempDir, "Sunum_Taslagi.pdf");
                File.WriteAllBytes(droppedPdfPath, "%PDF-1.4\n% test pdf content"u8.ToArray());
                var addedCount = editedNoteVm.AttachDroppedFiles(new[] { droppedPdfPath }, 120, 120);
                Assert.Equal(1, addedCount);
                editedNoteVm.SaveImmediately();
                var reloadedWithPdf = _repo.GetNoteById(editedNoteVm.NoteId, includeBlocks: true)!;
                var droppedPdfBlock = reloadedWithPdf.Blocks.Single(b => b.Type == BlockType.Pdf);
                Assert.Equal("Sunum_Taslagi.pdf", droppedPdfBlock.Content);
                Assert.Equal(120, droppedPdfBlock.PosX);
                Assert.Equal(120, droppedPdfBlock.PosY);
                Assert.StartsWith("Media/pdf_", droppedPdfBlock.ImageRelativePath);

                // Create a second uncategorized note and verify 'Kategorize Edilmemiş' sits at the BOTTOM of CategoryTree
                mainVm.CreateNewNote(null);
                var secondUncatVm = (ViewModels.NoteEditorViewModel)mainVm.SelectedTab!.Content;
                secondUncatVm.Blocks[0].Content = "İkinci kategorisiz not";
                secondUncatVm.SaveImmediately();

                var uncatGroup = mainVm.CategoryTree.LastOrDefault();
                Assert.NotNull(uncatGroup);
                Assert.True(uncatGroup!.IsVirtualGroup, "'Kategorize Edilmemiş' must appear at the bottom of the category tree.");
                Assert.Equal("Kategorize Edilmemiş", uncatGroup.Title);
                Assert.Equal(2, uncatGroup.Children.Count);

                // Exercise opening all remaining tab kinds (Templates removed)
                var firstNote = _repo.GetAllNotes().First();
                var firstCat = _repo.GetAllCategories().First();
                mainVm.OpenNoteTab(firstNote.Id);
                mainVm.OpenCategoryTab(firstCat.Id);
                mainVm.OpenPaymentsTab();
                mainVm.OpenTrashTab();
                mainVm.OpenSettingsTab();
                Assert.True(mainVm.Tabs.Count >= 6);

                // Instantiate every UserControl view + dialogs cleanly
                var activeNoteVm = (ViewModels.NoteEditorViewModel)mainVm.Tabs.First(t => t.Kind == TabKind.Note).Content;
                _ = new Views.DashboardView { DataContext = mainVm.DashboardVm };
                _ = new Views.NoteEditorView { DataContext = activeNoteVm };
                _ = new Views.CategoryView { DataContext = mainVm.Tabs.First(t => t.Kind == TabKind.Category).Content };
                _ = new Views.PaymentsView { DataContext = mainVm.Tabs.First(t => t.Kind == TabKind.Payments).Content };
                _ = new Views.TrashView { DataContext = mainVm.Tabs.First(t => t.Kind == TabKind.Trash).Content };
                _ = new Views.SettingsView { DataContext = mainVm.Tabs.First(t => t.Kind == TabKind.Settings).Content };
                _ = new Controls.CodeBlockControl();
                _ = new Controls.NoteSettingsDialog(activeNoteVm.CurrentNoteSnapshot, _repo.GetAllCategories());
                _ = new Controls.CategoryDialog();
                _ = new Controls.SplashWindow();
                _ = new Controls.UpdateDialog(
                    new UpdateService(currentVersionOverride: new Version(1, 0, 0)),
                    new UpdateInfo(new Version(1, 0, 0), new Version(1, 2, 0), "v1.2.0", "v1.2.0", "Test notları", "https://github.com/ogzhnylcn/KisiselAjanda/releases", "https://example.com/Setup.exe", "KisiselAjanda-Setup-1.2.0.exe", 75_000_000),
                    () => { });

                // Regression test: Deleting a note from inside NoteEditorViewModel MUST move it to Trash and NOT resurrect it on tab close!
                var deletedId = activeNoteVm.NoteId;
                activeNoteVm.DeleteNoteCommand.Execute(null);
                var dbDeleted = _repo.GetNoteById(deletedId, false);
                Assert.NotNull(dbDeleted);
                Assert.NotNull(dbDeleted!.DeletedAt);
                Assert.Contains(_repo.GetTrashEntries(), t => t.EntityType == "Note" && t.Id == deletedId);
                Assert.DoesNotContain(mainVm.Tabs, t => t.TabKey == $"note:{deletedId}");

                // Move remaining uncategorized note into a real category -> 'Kategorize Edilmemiş' disappears
                var remainingNote = _repo.GetAllNotes().Single();
                _repo.MoveNote(remainingNote.Id, firstCat.Id);
                Assert.DoesNotContain(mainVm.CategoryTree, n => n.IsVirtualGroup);

                // Add a subcategory under firstCat and verify sidebar child count badge values
                _repo.SaveCategory(new CategoryItem { Name = "Alt Proje", ParentId = firstCat.Id });
                var firstCatNode = mainVm.CategoryTree.Single(n => n.Id == firstCat.Id);
                Assert.Equal(2, firstCatNode.ChildCount);
                Assert.Equal(1, firstCatNode.SubCategoryCount);
                Assert.Equal(1, firstCatNode.NoteCount);
                Assert.Equal("1 alt kategori, 1 not", firstCatNode.ChildCountTooltip);

                // Verify explicit PinNode (does not unpin) vs UnpinItem
                mainVm.PinNode(firstCatNode);
                Assert.Contains(mainVm.PinnedItems, p => p.Id == firstCat.Id && p.IsCategory);
                var refreshedCatNode = mainVm.CategoryTree.Single(n => n.Id == firstCat.Id);
                mainVm.PinNode(refreshedCatNode); // calling PinNode again stays pinned!
                Assert.Contains(mainVm.PinnedItems, p => p.Id == firstCat.Id && p.IsCategory);
                mainVm.UnpinItem(firstCat.Id, isCategory: true);
                Assert.DoesNotContain(mainVm.PinnedItems, p => p.Id == firstCat.Id);

                // Verify top-tabbed SettingsViewModel tab switching
                var settingsVm = (ViewModels.SettingsViewModel)mainVm.Tabs.First(t => t.Kind == TabKind.Settings).Content;
                Assert.True(settingsVm.IsGeneralTab);
                settingsVm.SetVoiceBackupTabCommand.Execute(null);
                Assert.True(settingsVm.IsVoiceBackupTab);
                settingsVm.SetCloudUpdateTabCommand.Execute(null);
                Assert.True(settingsVm.IsCloudUpdateTab);
                settingsVm.SetGeneralTabCommand.Execute(null);
                Assert.True(settingsVm.IsGeneralTab);

                // Verify live Swiss Studio Dark <-> Light theme switching
                ThemeManager.ApplyTheme(AppThemeMode.Light);
                Assert.False(ThemeManager.IsDark);
                ThemeManager.ApplyTheme(AppThemeMode.Dark);
                Assert.True(ThemeManager.IsDark);

                // Verify Sidebar Left <-> Right switching
                mainVm.SidebarPosition = SidebarPosition.Right;
                Assert.Equal(SidebarPosition.Right, settingsStore.Load().SidebarPosition);
                mainVm.SidebarPosition = SidebarPosition.Left;
                Assert.Equal(SidebarPosition.Left, settingsStore.Load().SidebarPosition);

                // Verify Chrome tab close & Ctrl+Shift+T reopen
                mainVm.OpenNoteTab(remainingNote.Id);
                var noteTab = mainVm.Tabs.First(t => t.TabKey == $"note:{remainingNote.Id}");
                mainVm.CloseTab(noteTab);
                Assert.DoesNotContain(mainVm.Tabs, t => t.TabKey == noteTab.TabKey);
                mainVm.ReopenLastClosedTab();
                Assert.Contains(mainVm.Tabs, t => t.TabKey == noteTab.TabKey);

                // Verify Dashboard tab cannot be closed
                var dashTab = mainVm.Tabs.First(t => t.Kind == TabKind.Dashboard);
                mainVm.CloseTab(dashTab);
                Assert.Contains(mainVm.Tabs, t => t.Kind == TabKind.Dashboard);

                // Live-render MainWindow locally (skipped only on headless CI where interactive desktop may differ)
                if (!string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
                {
                    win.ShowInTaskbar = false;
                    win.Left = -20000;
                    win.Show();
                    PumpDispatcher(150);

                    mainVm.OpenSettingsTab();
                    mainVm.CreateNewNote(null);
                    mainVm.ToggleSidebarCommand.Execute(null);
                    mainVm.ToggleSidebarCommand.Execute(null);
                    mainVm.SidebarSearchQuery = "Alt Proje";
                    Assert.Single(mainVm.CategoryTree);
                    mainVm.SidebarSearchQuery = string.Empty;
                    win.WindowState = System.Windows.WindowState.Maximized;
                    PumpDispatcher(250);
                    var inset = WindowMaximizeHelper.ComputeMaximizedInset(win);
                    var statusBar = (System.Windows.Controls.Border)win.FindName("StatusBarBorder")!;
                    var statusBottomScreen = statusBar.PointToScreen(new System.Windows.Point(0, statusBar.ActualHeight));
                    var workArea = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(win).Handle).WorkingArea;
                    Assert.True(statusBottomScreen.Y <= workArea.Bottom + 1,
                        $"StatusBar bottom ({statusBottomScreen.Y}) overflowed taskbar workArea.Bottom ({workArea.Bottom})! Inset={inset}");

                    // Regression: switching from Settings back to Dashboard MUST keep full width (never shrink to 640px!)
                    mainVm.OpenSettingsTab();
                    PumpDispatcher(120);
                    mainVm.SelectedTab = dashTab;
                    PumpDispatcher(200);
                    Assert.True(mainVm.DashboardVm.CanvasViewportWidth > 900,
                        $"Dashboard shrunk after returning from Settings tab! Width={mainVm.DashboardVm.CanvasViewportWidth}");

                    win.WindowState = System.Windows.WindowState.Normal;
                    PumpDispatcher(100);
                    win.ForceClose();
                }
            }
            catch (Exception ex)
            {
                uiEx = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(uiEx);
    }

    private static void PumpDispatcher(int milliseconds)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds)
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    [Fact]
    public void LegacySchemaMigration_Adds2dColumnsWithoutDataLoss()
    {
        var migDir = Path.Combine(Path.GetTempPath(), "KisiselAjandaMig_" + Guid.NewGuid().ToString("N"));
        try
        {
            var migPaths = new AppPaths(migDir);
            var legacyConnStr = new SqliteConnectionStringBuilder { DataSource = migPaths.DatabasePath }.ToString();
            using (var c = new SqliteConnection(legacyConnStr))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE Notes (
                        Id TEXT PRIMARY KEY, CategoryId TEXT NULL, Title TEXT NOT NULL, IconKey TEXT NOT NULL DEFAULT 'file-text',
                        ColorHex TEXT NOT NULL DEFAULT '#94A3B8', Status INTEGER NOT NULL DEFAULT 0, IsTask INTEGER NOT NULL DEFAULT 0,
                        IsTaskCompleted INTEGER NOT NULL DEFAULT 0, IsPinned INTEGER NOT NULL DEFAULT 0, SortOrder INTEGER NOT NULL DEFAULT 0,
                        DueDate TEXT NULL, MaintenanceIntervalDays INTEGER NULL, LastCheckedAt TEXT NULL, NextCheckAt TEXT NULL,
                        CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL, DeletedAt TEXT NULL
                    );
                    CREATE TABLE NoteBlocks (
                        Id TEXT PRIMARY KEY, NoteId TEXT NOT NULL, Type INTEGER NOT NULL DEFAULT 0, SortOrder INTEGER NOT NULL DEFAULT 0,
                        Content TEXT NOT NULL DEFAULT '', Language TEXT NOT NULL DEFAULT 'csharp',
                        ImageRelativePath TEXT NOT NULL DEFAULT '', ImageCaption TEXT NOT NULL DEFAULT '', ChecklistJson TEXT NOT NULL DEFAULT '[]'
                    );
                    INSERT INTO Notes (Id, Title, CreatedAt, UpdatedAt) VALUES ('n1', 'Eski Not', '2026-12-01T10:00:00.0000000', '2026-12-01T10:00:00.0000000');
                    INSERT INTO NoteBlocks (Id, NoteId, Type, Content) VALUES ('b1', 'n1', 0, 'Eski icerik');
                    """;
                cmd.ExecuteNonQuery();
            }

            var migDb = new DatabaseContext(migPaths);
            migDb.Initialize();
            var migRepo = new AjandaRepository(migDb);

            var note = migRepo.GetNoteById("n1", includeBlocks: true);
            Assert.NotNull(note);
            Assert.Single(note!.Blocks);
            Assert.Equal("Eski icerik", note.Blocks[0].Content);
            Assert.Equal(24, note.Blocks[0].PosX);
            Assert.Equal(520, note.Blocks[0].BlockWidth);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(migDir)) Directory.Delete(migDir, true); } catch { }
        }
    }

    [Fact]
    public void UpdateService_ParsesGitHubReleaseAndComparesVersionsCorrectly()
    {
        var sampleJson = """
            {
              "tag_name": "v1.2.0",
              "name": "Kişisel Ajanda v1.2.0",
              "body": "- Yeni özellikler eklendi\n- Hata düzeltmeleri",
              "html_url": "https://github.com/ogzhnylcn/KisiselAjanda/releases/tag/v1.2.0",
              "assets": [
                {
                  "name": "checksums.txt",
                  "browser_download_url": "https://example.com/checksums.txt",
                  "size": 128
                },
                {
                  "name": "KisiselAjanda-Setup-1.2.0.exe",
                  "browser_download_url": "https://example.com/KisiselAjanda-Setup-1.2.0.exe",
                  "size": 78643200
                }
              ]
            }
            """;

        var newerResult = UpdateService.ParseReleaseJson(sampleJson, new Version(1, 0, 0));
        Assert.True(newerResult.Success);
        Assert.NotNull(newerResult.UpdateInfo);
        Assert.True(newerResult.UpdateInfo!.IsUpdateAvailable);
        Assert.Equal(new Version(1, 2, 0), newerResult.UpdateInfo.LatestVersion);
        Assert.Equal("KisiselAjanda-Setup-1.2.0.exe", newerResult.UpdateInfo.InstallerFileName);
        Assert.Equal("https://example.com/KisiselAjanda-Setup-1.2.0.exe", newerResult.UpdateInfo.InstallerDownloadUrl);

        var sameResult = UpdateService.ParseReleaseJson(sampleJson, new Version(1, 2, 0));
        Assert.True(sameResult.Success);
        Assert.False(sameResult.UpdateInfo!.IsUpdateAvailable);

        Assert.Equal(new Version(2, 1, 3), UpdateService.ParseTagVersion("v2.1.3-beta"));
    }

    [Fact]
    public void PdfBlock_MediaSaveFts5SearchAndMarkdownExport_WorkEndToEnd()
    {
        var media = new MediaService(_paths);
        var sourcePdf = Path.Combine(_tempDir, "Proje_Sartnamesi.pdf");
        File.WriteAllBytes(sourcePdf, new byte[2048]);

        var relPath = media.SavePdfFromFile(sourcePdf);
        Assert.NotNull(relPath);
        Assert.StartsWith("Media/pdf_", relPath);
        Assert.EndsWith(".pdf", relPath);
        Assert.True(File.Exists(_paths.ResolveMediaPath(relPath!)));
        Assert.Contains("KB", media.GetFormattedFileSize(relPath!));

        var note = _repo.SaveNote(new NoteItem
        {
            Title = "PDF Fikir Notu",
            Blocks = new()
            {
                new()
                {
                    Type = BlockType.Pdf,
                    Content = "Proje_Sartnamesi.pdf",
                    ImageRelativePath = relPath,
                    ImageCaption = "Mimari diyagram özeti",
                    PosX = 420,
                    PosY = 180,
                    BlockWidth = 360,
                    BlockHeight = 155
                }
            }
        });

        var reloaded = _repo.GetNoteById(note.Id, includeBlocks: true)!;
        Assert.Single(reloaded.Blocks);
        Assert.Equal(BlockType.Pdf, reloaded.Blocks[0].Type);
        Assert.Equal("Proje_Sartnamesi.pdf", reloaded.Blocks[0].Content);
        Assert.Equal(relPath, reloaded.Blocks[0].ImageRelativePath);
        Assert.Equal(420, reloaded.Blocks[0].PosX);

        // FTS5 search hits both filename and caption
        Assert.Contains(_repo.SearchAll("Proje_Sartnamesi"), r => r.EntityType == "Note" && r.Id == note.Id);
        Assert.Contains(_repo.SearchAll("Mimari diyagram"), r => r.EntityType == "Note" && r.Id == note.Id);

        // Markdown export includes PDF entry
        var md = MarkdownExportService.ExportNoteToMarkdown(reloaded, "Fikirler");
        Assert.Contains("Proje_Sartnamesi.pdf", md);
        Assert.Contains(relPath, md);
        Assert.Contains("Mimari diyagram özeti", md);
    }

    [Fact]
    public void Payments_CustomBillingCycleStartDay_CalculatesPeriodAndTotalsAccurately()
    {
        // Range math checks
        Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)),
            AjandaRepository.GetPaymentCycleRange(new DateTime(2026, 12, 15), 1));
        Assert.Equal((new DateTime(2026, 12, 10), new DateTime(2027, 1, 9)),
            AjandaRepository.GetPaymentCycleRange(new DateTime(2026, 12, 12), 10));
        Assert.Equal((new DateTime(2026, 12, 10), new DateTime(2027, 1, 9)),
            AjandaRepository.GetPaymentCycleRange(new DateTime(2027, 1, 5), 10));
        Assert.Equal((new DateTime(2027, 1, 10), new DateTime(2027, 2, 9)),
            AjandaRepository.GetPaymentCycleRange(new DateTime(2027, 1, 10), 10));

        // Monthly payment due Dec 15 (300 TL) + one-time due Jan 8 (250 TL) + future payment due Jan 12 (600 TL)
        var monthly = _repo.SavePayment(new PaymentItem
        {
            Title = "İnternet",
            Amount = 300,
            DueDate = new DateTime(2026, 12, 15),
            Recurrence = RecurrenceType.Monthly
        });
        _repo.SavePayment(new PaymentItem
        {
            Title = "Yurt Aidatı",
            Amount = 250,
            DueDate = new DateTime(2027, 1, 8),
            Recurrence = RecurrenceType.OneTime
        });
        _repo.SavePayment(new PaymentItem
        {
            Title = "Sonraki Dönem Faturası",
            Amount = 600,
            DueDate = new DateTime(2027, 1, 12),
            Recurrence = RecurrenceType.Monthly
        });

        // On Dec 12 with 10th-to-10th cycle (Dec 10 – Jan 9): 300 + 250 = 550 (excludes Jan 12's 600)
        var (beforePayTotal, beforePayRem) = _repo.GetCurrentMonthPaymentTotals(10, new DateTime(2026, 12, 12));
        Assert.Equal(550, beforePayTotal);
        Assert.Equal(550, beforePayRem);

        // Same cycle on Jan 5 (before the 10th reset)
        var (jan5Total, jan5Rem) = _repo.GetCurrentMonthPaymentTotals(10, new DateTime(2027, 1, 5));
        Assert.Equal(550, jan5Total);
        Assert.Equal(550, jan5Rem);

        // Mark Dec 15 monthly payment paid -> advances due date to Jan 15 (next cycle!)
        _repo.MarkPaymentPaid(monthly.Id);

        // In Dec 10 – Jan 9 cycle: total still 550 (300 paid + 250 remaining), remaining drops to 250
        var (afterPayTotal, afterPayRem) = _repo.GetCurrentMonthPaymentTotals(10, new DateTime(2026, 12, 20));
        Assert.Equal(550, afterPayTotal);
        Assert.Equal(250, afterPayRem);

        // On Jan 10 (new cycle Jan 10 – Feb 9): Dec 15 paid history resets!
        // Remaining includes Jan 8 unpaid (250) + Jan 12 (600) + Jan 15 next month internet (300) = 1150
        var (nextCycleTotal, nextCycleRem) = _repo.GetCurrentMonthPaymentTotals(10, new DateTime(2027, 1, 10));
        Assert.Equal(1150, nextCycleTotal);
        Assert.Equal(1150, nextCycleRem);
    }

    [Fact]
    public void SidebarSortingAndInlineSearch_SubcategoriesFirstTurkishAZ_AndUncategorizedAtBottom()
    {
        var catZ = _repo.SaveCategory(new CategoryItem { Name = "Zebra" });
        var catC = _repo.SaveCategory(new CategoryItem { Name = "Çalışma" });
        var catA = _repo.SaveCategory(new CategoryItem { Name = "Ada" });
        var catO = _repo.SaveCategory(new CategoryItem { Name = "Özel" });

        // Inside Ada: mix subcategories and notes with Turkish characters
        _repo.SaveCategory(new CategoryItem { Name = "Şube", ParentId = catA.Id });
        _repo.SaveCategory(new CategoryItem { Name = "Birim", ParentId = catA.Id });
        _repo.SaveNote(new NoteItem { CategoryId = catA.Id, Title = "Üçüncü Not" });
        _repo.SaveNote(new NoteItem { CategoryId = catA.Id, Title = "Aylık Plan" });
        _repo.SaveNote(new NoteItem { CategoryId = catA.Id, Title = "Çizim" });
        _repo.SaveNote(new NoteItem { CategoryId = null, Title = "Serbest Taslak" });

        var settingsStore = new SettingsStore(_paths);
        var media = new MediaService(_paths);
        var backup = new BackupService(_db, _paths);
        var notifications = new NotificationService(null);
        var sync = new GoogleDriveSyncService(_paths, backup, settingsStore);
        var mainVm = new ViewModels.MainViewModel(_paths, settingsStore, _repo, media, backup, sync, notifications);

        // Root order: Turkish A-Z categories, followed by Kategorize Edilmemiş at the VERY BOTTOM
        Assert.Equal(new[] { "Ada", "Çalışma", "Özel", "Zebra", "Kategorize Edilmemiş" },
            mainVm.CategoryTree.Select(n => n.Title).ToArray());
        Assert.True(mainVm.CategoryTree.Last().IsVirtualGroup);

        // Inside Ada: subcategories FIRST (A-Z), then notes BELOW (A-Z)
        var adaNode = mainVm.CategoryTree.First();
        Assert.Equal(new[] { "Birim", "Şube", "Aylık Plan", "Çizim", "Üçüncü Not" },
            adaNode.Children.Select(c => c.Title).ToArray());
        Assert.True(adaNode.Children[0].IsCategory);
        Assert.True(adaNode.Children[1].IsCategory);
        Assert.False(adaNode.Children[2].IsCategory);
        Assert.False(adaNode.Children[3].IsCategory);
        Assert.False(adaNode.Children[4].IsCategory);

        // Inline search matching a note title -> expands parent category and hides unrelated ones
        mainVm.SidebarSearchQuery = "Çizim";
        Assert.Single(mainVm.CategoryTree);
        Assert.Equal("Ada", mainVm.CategoryTree[0].Title);
        Assert.True(mainVm.CategoryTree[0].IsExpanded);
        Assert.Single(mainVm.CategoryTree[0].Children);
        Assert.Equal("Çizim", mainVm.CategoryTree[0].Children[0].Title);

        // Inline search matching a category name -> includes that category and its contents
        mainVm.SidebarSearchQuery = "Özel";
        Assert.Single(mainVm.CategoryTree);
        Assert.Equal("Özel", mainVm.CategoryTree[0].Title);

        // Inline search with no match
        mainVm.SidebarSearchQuery = "olmayan-kelime-xyz";
        Assert.Empty(mainVm.CategoryTree);
        Assert.True(mainVm.IsSidebarSearchEmptyResult);

        // Clearing search restores full tree
        mainVm.ClearSidebarSearchCommand.Execute(null);
        Assert.Equal(5, mainVm.CategoryTree.Count);
        Assert.False(mainVm.IsSidebarSearchEmptyResult);
    }

    [Fact]
    public void DashboardLayout_ProportionalScalingCollapseHideAndPersistence_WorkCleanly()
    {
        var settingsStore = new SettingsStore(_paths);
        var dashVm = new ViewModels.DashboardViewModel(_repo, (_, _) => { }, () => { }, () => { }, settingsStore);

        // Collapse Pinned widget -> compact pill height (52px)
        dashVm.ToggleWidgetCollapsed(ViewModels.DashboardViewModel.PinnedWidgetId);
        Assert.True(dashVm.PinnedWidget.IsCollapsed);
        Assert.Equal(ViewModels.DashboardWidgetState.CollapsedHeight, dashVm.PinnedWidget.RenderHeight);

        // Hide Pinned widget -> appears in HiddenWidgets
        dashVm.HideWidget(ViewModels.DashboardViewModel.PinnedWidgetId);
        Assert.True(dashVm.PinnedWidget.IsHidden);
        Assert.Contains(dashVm.HiddenWidgets, w => w.WidgetId == ViewModels.DashboardViewModel.PinnedWidgetId);

        // Move & resize Active widget and persist
        dashVm.ActiveWidget.Column = 2;
        dashVm.ActiveWidget.ColumnSpan = 16;
        dashVm.ActiveWidget.PosY = 32;
        dashVm.ActiveWidget.Height = 352;
        dashVm.SaveLayoutToSettings();

        // Reload in a brand new DashboardViewModel -> state persists identically
        var reloadedVm = new ViewModels.DashboardViewModel(_repo, (_, _) => { }, () => { }, () => { }, settingsStore);
        Assert.True(reloadedVm.PinnedWidget.IsHidden);
        Assert.True(reloadedVm.PinnedWidget.IsCollapsed);
        Assert.Equal(2, reloadedVm.ActiveWidget.Column);
        Assert.Equal(16, reloadedVm.ActiveWidget.ColumnSpan);
        Assert.Equal(32, reloadedVm.ActiveWidget.PosY);
        Assert.Equal(352, reloadedVm.ActiveWidget.Height);

        // Scaling up to a large monitor scales PixelLeft & PixelWidth proportionally with zero overflow
        reloadedVm.UpdateViewportWidth(1440);
        Assert.True(reloadedVm.ActiveWidget.PixelLeft + reloadedVm.ActiveWidget.PixelWidth <= reloadedVm.CanvasViewportWidth);
        Assert.Equal(120, reloadedVm.ActiveWidget.PixelLeft); // 2/24 * 1440 = 120

        // Transient 0px width updates during tab switch MUST be ignored (prevents half-screen shrink!)
        reloadedVm.UpdateViewportWidth(0);
        Assert.Equal(1440, reloadedVm.CanvasViewportWidth);

        // Smooth pixel-by-pixel drag & resize persists continuous XRatio / WidthRatio
        reloadedVm.ActiveWidget.SetPixelPosition(185, 1440);
        reloadedVm.ActiveWidget.SetPixelWidth(513, 1440);
        reloadedVm.SaveLayoutToSettings();
        var reloadedSmooth = new ViewModels.DashboardViewModel(_repo, (_, _) => { }, () => { }, () => { }, settingsStore);
        reloadedSmooth.UpdateViewportWidth(1440);
        Assert.InRange(reloadedSmooth.ActiveWidget.PixelLeft, 184, 186);
        Assert.InRange(reloadedSmooth.ActiveWidget.PixelWidth, 512, 514);

        // CategoryOption.ToString() returns DisplayName (never class name in ComboBox!)
        var opt = new Controls.CategoryOption { CategoryId = "c1", DisplayName = "Masaüstü Araçlar" };
        Assert.Equal("Masaüstü Araçlar", opt.ToString());

        // HexToBrushConverter translucent opacity parameter (Stil 5 Mini Icon Badges)
        var hexConv = new Converters.HexToBrushConverter();
        var tinted = Assert.IsType<System.Windows.Media.SolidColorBrush>(
            hexConv.Convert("#EB4D2D", typeof(System.Windows.Media.Brush), "0.16", System.Globalization.CultureInfo.InvariantCulture));
        Assert.InRange(tinted.Color.A, (byte)38, (byte)44);

        // Reset restores defaults
        reloadedSmooth.ResetLayoutCommand.Execute(null);
        Assert.False(reloadedSmooth.PinnedWidget.IsHidden);
        Assert.False(reloadedSmooth.PinnedWidget.IsCollapsed);
        Assert.Equal(0, reloadedSmooth.ActiveWidget.Column);
    }

    [Fact]
    public void VoiceDictation_CleanSegmentAndTextInsertion_WorkCorrectly()
    {
        Assert.Equal("Merhaba dünya", VoiceDictationService.CleanSegmentText(" [BLANK_AUDIO]  Merhaba   dünya (müzik) "));
        Assert.Equal(string.Empty, VoiceDictationService.CleanSegmentText("[SILENCE]"));

        var media = new MediaService(_paths);
        var blockVm = new ViewModels.NoteBlockViewModel(
            new NoteBlock { Type = BlockType.Text, Content = "Bugün yapılacaklar:" },
            media, _paths, () => { }, () => { }, _ => { });

        blockVm.InsertDictatedText("markete uğra.");
        Assert.Equal("Bugün yapılacaklar: markete uğra.", blockVm.Content);

        // Insert right in the middle at saved cursor position
        blockVm.LastCaretIndex = "Bugün ".Length;
        blockVm.InsertDictatedText("mutlaka");
        Assert.Equal("Bugün mutlaka yapılacaklar: markete uğra.", blockVm.Content);
    }

    [Fact]
    public void NoteEditor_ZeroOverlap_BlocksNeverOverlapOnMoveResizeOrDrop()
    {
        var media = new MediaService(_paths);
        var note = _repo.SaveNote(new NoteItem
        {
            Title = "Çakışma Testi",
            Blocks = new()
            {
                new() { Type = BlockType.Text, Content = "Blok A", PosX = 24, PosY = 24, BlockWidth = 400, BlockHeight = 160, ZIndex = 1 },
                new() { Type = BlockType.Text, Content = "Blok B", PosX = 480, PosY = 24, BlockWidth = 360, BlockHeight = 160, ZIndex = 2 }
            }
        });

        var vm = new ViewModels.NoteEditorViewModel(
            _repo, media, _paths, note.Id,
            _ => { }, (_, _, _, _) => { }, _ => { }, _ => { });
        var blockA = vm.Blocks[0];
        var blockB = vm.Blocks[1];

        // 1) Attempting to drag Block B directly on top of Block A must NEVER produce an overlap
        var (safeX, safeY) = vm.FindNonOverlappingMovePosition(blockB, 100, 50);
        Assert.False(ViewModels.NoteEditorViewModel.RectsOverlap(
            safeX, safeY, blockB.BlockWidth, blockB.BlockHeight,
            blockA.PosX, blockA.PosY, blockA.BlockWidth, blockA.BlockHeight));

        // 2) Attempting to resize Block A rightwards into Block B stops cleanly at MinBlockGap before Block B
        var (clampedW, _) = vm.ClampNonOverlappingResize(blockA, 600, blockA.BlockHeight);
        Assert.Equal(blockB.PosX - blockA.PosX - ViewModels.NoteEditorViewModel.MinBlockGap, clampedW);
        Assert.False(ViewModels.NoteEditorViewModel.RectsOverlap(
            blockA.PosX, blockA.PosY, clampedW, blockA.BlockHeight,
            blockB.PosX, blockB.PosY, blockB.BlockWidth, blockB.BlockHeight));

        // 3) Dropping a file right on top of Block A pushes the new block cleanly out of overlap
        var pdfPath = Path.Combine(_tempDir, "OverlapCheck.pdf");
        File.WriteAllBytes(pdfPath, "%PDF-1.4\n"u8.ToArray());
        Assert.Equal(1, vm.AttachDroppedFiles(new[] { pdfPath }, 40, 40));
        var pdfBlock = vm.Blocks.Single(b => b.Type == BlockType.Pdf);
        Assert.False(ViewModels.NoteEditorViewModel.RectsOverlap(
            pdfBlock.PosX, pdfBlock.PosY, pdfBlock.BlockWidth, pdfBlock.EstimateHeight(),
            blockA.PosX, blockA.PosY, blockA.BlockWidth, blockA.BlockHeight));
    }

    [Fact]
    public void Dashboard_ZeroOverlapAndCollapseCompaction_WorkCleanly()
    {
        var settingsStore = new SettingsStore(_paths);
        var dashVm = new ViewModels.DashboardViewModel(_repo, (_, _) => { }, () => { }, () => { }, settingsStore);
        dashVm.UpdateViewportWidth(1200);

        // 1) Default layout has ZERO overlaps between any pair of widgets
        for (int i = 0; i < dashVm.AllWidgets.Count; i++)
        {
            for (int j = i + 1; j < dashVm.AllWidgets.Count; j++)
            {
                var a = dashVm.AllWidgets[i];
                var b = dashVm.AllWidgets[j];
                Assert.False(ViewModels.DashboardViewModel.WidgetsOverlap(
                    a.PixelLeft, a.PosY, a.PixelWidth, a.RenderHeight,
                    b.PixelLeft, b.PosY, b.PixelWidth, b.RenderHeight),
                    $"Default widgets {a.WidgetId} and {b.WidgetId} overlapped!");
            }
        }

        // 2) Trying to drag MaintenanceWidget on top of ActiveWidget is blocked from overlapping
        var (safeX, safeY) = dashVm.FindNonOverlappingMovePosition(dashVm.MaintenanceWidget, 80, 40);
        Assert.False(ViewModels.DashboardViewModel.WidgetsOverlap(
            safeX, safeY, dashVm.MaintenanceWidget.PixelWidth, dashVm.MaintenanceWidget.RenderHeight,
            dashVm.ActiveWidget.PixelLeft, dashVm.ActiveWidget.PosY, dashVm.ActiveWidget.PixelWidth, dashVm.ActiveWidget.RenderHeight));

        // 3) Trying to resize ActiveWidget rightwards into MaintenanceWidget or downwards into PaymentsWidget clamps cleanly
        var (clampedW, clampedH) = dashVm.ClampNonOverlappingResize(dashVm.ActiveWidget, 950, 500);
        Assert.True(dashVm.ActiveWidget.PixelLeft + clampedW + ViewModels.DashboardViewModel.WidgetGapX <= dashVm.MaintenanceWidget.PixelLeft + 0.5);
        Assert.True(dashVm.ActiveWidget.PosY + clampedH + ViewModels.DashboardViewModel.WidgetGapY <= dashVm.PaymentsWidget.PosY + 0.5);

        // 4) Collapsing ActiveWidget pulls PaymentsWidget right up (closing the empty vertical gap!)
        dashVm.ToggleWidgetCollapsed(ViewModels.DashboardViewModel.ActiveWidgetId);
        Assert.True(dashVm.ActiveWidget.IsCollapsed);
        Assert.Equal(ViewModels.DashboardWidgetState.CollapsedHeight + ViewModels.DashboardViewModel.WidgetGapY, dashVm.PaymentsWidget.PosY);
        Assert.Equal(304, dashVm.PinnedWidget.PosY); // Right column remains undisturbed

        // 5) Expanding ActiveWidget pushes PaymentsWidget cleanly back down with zero overlap
        dashVm.ToggleWidgetCollapsed(ViewModels.DashboardViewModel.ActiveWidgetId);
        Assert.False(dashVm.ActiveWidget.IsCollapsed);
        Assert.Equal(288 + ViewModels.DashboardViewModel.WidgetGapY, dashVm.PaymentsWidget.PosY);

        // 6) Hiding MaintenanceWidget pulls PinnedWidget right up to Y=0, and showing it again pushes PinnedWidget cleanly back down
        dashVm.HideWidget(ViewModels.DashboardViewModel.MaintenanceWidgetId);
        Assert.Equal(0, dashVm.PinnedWidget.PosY);
        dashVm.ShowWidget(ViewModels.DashboardViewModel.MaintenanceWidgetId);
        Assert.Equal(288 + ViewModels.DashboardViewModel.WidgetGapY, dashVm.PinnedWidget.PosY);

        // 7) Collapsing bottom card first, then top card, pulls collapsed bottom card directly under collapsed top card (no empty gap!)
        dashVm.ToggleWidgetCollapsed(ViewModels.DashboardViewModel.PinnedWidgetId);
        Assert.Equal(304, dashVm.PinnedWidget.PosY);
        dashVm.ToggleWidgetCollapsed(ViewModels.DashboardViewModel.MaintenanceWidgetId);
        Assert.Equal(ViewModels.DashboardWidgetState.CollapsedHeight + ViewModels.DashboardViewModel.WidgetGapY, dashVm.PinnedWidget.PosY);
    }
}
