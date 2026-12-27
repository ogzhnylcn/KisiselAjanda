using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KisiselAjanda.Data;
using KisiselAjanda.Models;
using KisiselAjanda.Services;

namespace KisiselAjanda.ViewModels;

public class ChecklistItemViewModel : ObservableObject
{
    private readonly Action _onChanged;
    private string _text = string.Empty;
    private bool _isChecked;

    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public string Text
    {
        get => _text;
        set { if (SetProperty(ref _text, value)) _onChanged(); }
    }

    public bool IsChecked
    {
        get => _isChecked;
        set { if (SetProperty(ref _isChecked, value)) _onChanged(); }
    }

    public ChecklistItemViewModel(ChecklistEntry entry, Action onChanged)
    {
        Id = entry.Id;
        _text = entry.Text;
        _isChecked = entry.IsChecked;
        _onChanged = onChanged;
    }

    public ChecklistEntry ToModel() => new() { Id = Id, Text = Text, IsChecked = IsChecked };
}

public class NoteBlockViewModel : ObservableObject
{
    public const double MinBlockWidth = 220;
    public const double MaxBlockWidth = 2200;
    public const double MinBlockHeight = 96;
    public const double MaxBlockHeight = 1800;

    private readonly Action _onContentChanged;
    private readonly Action _onLayoutChanged;
    private readonly MediaService _media;
    private string _content = string.Empty;
    private string _language = "csharp";
    private string _imageRelativePath = string.Empty;
    private string _imageCaption = string.Empty;
    private BitmapImage? _imageSource;
    private double _posX = 24;
    private double _posY = 24;
    private double _blockWidth = 520;
    private double _blockHeight;
    private int _zIndex;
    private bool _isDictating;
    private bool _isDictationBusy;
    private string _dictationStatusLabel = string.Empty;

    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public BlockType Type { get; init; }

    public bool IsText => Type == BlockType.Text;
    public bool IsChecklist => Type == BlockType.Checklist;
    public bool IsCode => Type == BlockType.Code;
    public bool IsImage => Type == BlockType.Image;
    public bool IsPdf => Type == BlockType.Pdf;

    public string TypeLabel => Type switch
    {
        BlockType.Text => "Metin",
        BlockType.Checklist => "Yapılacaklar",
        BlockType.Code => "Kod Bloğu",
        BlockType.Image => "Görsel",
        BlockType.Pdf => "PDF Belgesi",
        _ => "Blok"
    };

    public string TypeIconKey => Type switch
    {
        BlockType.Text => "file-text",
        BlockType.Checklist => "check-square",
        BlockType.Code => "code",
        BlockType.Image => "image",
        BlockType.Pdf => "file-pdf",
        _ => "file-text"
    };

    public string TypeAccentHex => Type switch
    {
        BlockType.Text => "#929087",
        BlockType.Checklist => "#5BB98B",
        BlockType.Code => "#7CA6D1",
        BlockType.Image => "#DF9F49",
        BlockType.Pdf => "#EB4D2D",
        _ => "#929087"
    };

    public bool IsDictating
    {
        get => _isDictating;
        set
        {
            if (SetProperty(ref _isDictating, value))
            {
                OnPropertyChanged(nameof(DictationTooltip));
            }
        }
    }

    public bool IsDictationBusy
    {
        get => _isDictationBusy;
        set => SetProperty(ref _isDictationBusy, value);
    }

    public string DictationStatusLabel
    {
        get => _dictationStatusLabel;
        set
        {
            if (SetProperty(ref _dictationStatusLabel, value))
                OnPropertyChanged(nameof(HasDictationStatusLabel));
        }
    }

    public bool HasDictationStatusLabel => !string.IsNullOrWhiteSpace(_dictationStatusLabel);

    public string DictationTooltip => IsDictating
        ? "Kaydı durdur ve yazıya dök (Whisper)"
        : "Sesli not al — Yerel çevrimdışı Whisper";

    /// <summary>Optional caret index tracked by the TextBox so speech inserts right at cursor.</summary>
    public int? LastCaretIndex { get; set; }

    public void InsertDictatedText(string dictatedText)
    {
        if (string.IsNullOrWhiteSpace(dictatedText)) return;
        var clean = dictatedText.Trim();
        var current = Content ?? string.Empty;

        if (LastCaretIndex is int pos && pos >= 0 && pos <= current.Length)
        {
            var before = current[..pos];
            var after = current[pos..];
            var leadingSpace = before.Length > 0 && !char.IsWhiteSpace(before[^1]) ? " " : string.Empty;
            var trailingSpace = after.Length > 0 && !char.IsWhiteSpace(after[0]) ? " " : string.Empty;
            Content = before + leadingSpace + clean + trailingSpace + after;
            LastCaretIndex = (before + leadingSpace + clean).Length;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(current))
                Content = clean;
            else
            {
                var sep = char.IsWhiteSpace(current[^1]) ? string.Empty : " ";
                Content = current + sep + clean;
            }
            LastCaretIndex = Content.Length;
        }
    }

    public string Content
    {
        get => _content;
        set { if (SetProperty(ref _content, value)) _onContentChanged(); }
    }

    public string Language
    {
        get => _language;
        set { if (SetProperty(ref _language, value)) _onContentChanged(); }
    }

    public string ImageRelativePath
    {
        get => _imageRelativePath;
        set
        {
            if (SetProperty(ref _imageRelativePath, value))
            {
                ImageSource = _media.LoadBitmap(value);
                _onContentChanged();
            }
        }
    }

    public string ImageCaption
    {
        get => _imageCaption;
        set { if (SetProperty(ref _imageCaption, value)) _onContentChanged(); }
    }

    public BitmapImage? ImageSource
    {
        get => _imageSource;
        private set => SetProperty(ref _imageSource, value);
    }

    public double PosX
    {
        get => _posX;
        set
        {
            var clamped = Math.Max(4, Math.Round(value, 1));
            if (SetProperty(ref _posX, clamped)) _onLayoutChanged();
        }
    }

    public double PosY
    {
        get => _posY;
        set
        {
            var clamped = Math.Max(4, Math.Round(value, 1));
            if (SetProperty(ref _posY, clamped)) _onLayoutChanged();
        }
    }

    public double BlockWidth
    {
        get => _blockWidth;
        set
        {
            var clamped = Math.Clamp(Math.Round(value, 1), MinBlockWidth, MaxBlockWidth);
            if (SetProperty(ref _blockWidth, clamped)) _onLayoutChanged();
        }
    }

    /// <summary>0 means Auto height (expands naturally with content).</summary>
    public double BlockHeight
    {
        get => _blockHeight;
        set
        {
            var normalized = value <= 0 ? 0 : Math.Clamp(Math.Round(value, 1), MinBlockHeight, MaxBlockHeight);
            if (SetProperty(ref _blockHeight, normalized))
            {
                OnPropertyChanged(nameof(EffectiveHeight));
                _onLayoutChanged();
            }
        }
    }

    public double EffectiveHeight => _blockHeight > 0 ? _blockHeight : double.NaN;

    public int ZIndex
    {
        get => _zIndex;
        set => SetProperty(ref _zIndex, value);
    }

    public ObservableCollection<ChecklistItemViewModel> ChecklistItems { get; } = new();

    public string ChecklistProgressText
    {
        get
        {
            var done = ChecklistItems.Count(x => x.IsChecked);
            return $"{done}/{ChecklistItems.Count}";
        }
    }

    public string PdfFileSizeText => Type == BlockType.Pdf ? _media.GetFormattedFileSize(ImageRelativePath) : string.Empty;

    public ICommand AddChecklistItemCommand { get; }
    public ICommand RemoveChecklistItemCommand { get; }
    public ICommand DeleteBlockCommand { get; }
    public ICommand OpenImageExternalCommand { get; }
    public ICommand OpenPdfCommand { get; }
    public ICommand ShowPdfInFolderCommand { get; }
    public ICommand ToggleDictationCommand { get; }

    public NoteBlockViewModel(
        NoteBlock model,
        MediaService media,
        AppPaths paths,
        Action onContentChanged,
        Action onLayoutChanged,
        Action<NoteBlockViewModel> deleteBlock,
        Action<NoteBlockViewModel>? toggleDictation = null)
    {
        _media = media;
        _onContentChanged = onContentChanged;
        _onLayoutChanged = onLayoutChanged;
        Id = string.IsNullOrWhiteSpace(model.Id) ? Guid.NewGuid().ToString("N") : model.Id;
        Type = model.Type;
        _content = model.Content ?? string.Empty;
        _language = string.IsNullOrWhiteSpace(model.Language) ? "csharp" : model.Language;
        _imageRelativePath = model.ImageRelativePath ?? string.Empty;
        _imageCaption = model.ImageCaption ?? string.Empty;
        _posX = Math.Max(8, model.PosX);
        _posY = Math.Max(8, model.PosY);
        _blockWidth = model.BlockWidth >= MinBlockWidth ? model.BlockWidth : GetDefaultWidth(model.Type);
        _blockHeight = model.BlockHeight > 0 ? Math.Clamp(model.BlockHeight, MinBlockHeight, MaxBlockHeight) : 0;
        _zIndex = model.ZIndex;

        if (Type == BlockType.Image && !string.IsNullOrWhiteSpace(_imageRelativePath))
            _imageSource = _media.LoadBitmap(_imageRelativePath);

        if (Type == BlockType.Checklist)
        {
            foreach (var ci in model.ChecklistItems)
            {
                ChecklistItems.Add(new ChecklistItemViewModel(ci, () =>
                {
                    OnPropertyChanged(nameof(ChecklistProgressText));
                    _onContentChanged();
                }));
            }
            if (ChecklistItems.Count == 0)
            {
                ChecklistItems.Add(new ChecklistItemViewModel(new ChecklistEntry(), () =>
                {
                    OnPropertyChanged(nameof(ChecklistProgressText));
                    _onContentChanged();
                }));
            }
        }

        AddChecklistItemCommand = new RelayCommand(() =>
        {
            ChecklistItems.Add(new ChecklistItemViewModel(new ChecklistEntry(), () =>
            {
                OnPropertyChanged(nameof(ChecklistProgressText));
                _onContentChanged();
            }));
            OnPropertyChanged(nameof(ChecklistProgressText));
            _onContentChanged();
        });

        RemoveChecklistItemCommand = new RelayCommand<ChecklistItemViewModel>(item =>
        {
            if (item == null) return;
            ChecklistItems.Remove(item);
            OnPropertyChanged(nameof(ChecklistProgressText));
            _onContentChanged();
        });

        DeleteBlockCommand = new RelayCommand(() => deleteBlock(this));
        OpenImageExternalCommand = new RelayCommand(() =>
        {
            var full = paths.ResolveMediaPath(ImageRelativePath);
            if (!string.IsNullOrEmpty(full) && File.Exists(full))
            {
                Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            }
        });
        OpenPdfCommand = new RelayCommand(() =>
        {
            var full = paths.ResolveMediaPath(ImageRelativePath);
            if (!string.IsNullOrEmpty(full) && File.Exists(full))
            {
                Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            }
        });
        ShowPdfInFolderCommand = new RelayCommand(() =>
        {
            var full = paths.ResolveMediaPath(ImageRelativePath);
            if (!string.IsNullOrEmpty(full) && File.Exists(full))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{full}\"") { UseShellExecute = true });
            }
        });
        ToggleDictationCommand = new RelayCommand(() => toggleDictation?.Invoke(this), () => !IsDictationBusy);
    }

    public static double GetDefaultWidth(BlockType type) => type switch
    {
        BlockType.Checklist => 380,
        BlockType.Image => 420,
        BlockType.Pdf => 360,
        BlockType.Code => 560,
        _ => 520
    };

    public double EstimateHeight() => BlockHeight > 0 ? BlockHeight : Type switch
    {
        BlockType.Image => 300,
        BlockType.Pdf => 155,
        BlockType.Code => 210,
        BlockType.Checklist => 130 + ChecklistItems.Count * 28,
        _ => 150
    };

    public NoteBlock ToModel(string noteId, int order) => new()
    {
        Id = Id,
        NoteId = noteId,
        Type = Type,
        SortOrder = order,
        Content = Content,
        Language = Language,
        ImageRelativePath = ImageRelativePath,
        ImageCaption = ImageCaption,
        ChecklistItems = ChecklistItems.Select(x => x.ToModel()).ToList(),
        PosX = PosX,
        PosY = PosY,
        BlockWidth = BlockWidth,
        BlockHeight = BlockHeight,
        ZIndex = ZIndex
    };
}

public class NoteEditorViewModel : ObservableObject
{
    private readonly AjandaRepository _repo;
    private readonly MediaService _media;
    private readonly AppPaths _paths;
    private readonly Action<string> _statusChanged;
    private readonly Action<string, string, string, string> _tabHeaderUpdated;
    private readonly Action<NoteEditorViewModel> _openSettingsCallback;
    private readonly Action<string> _noteDeletedCallback;
    private readonly VoiceDictationService? _voiceService;
    private readonly DispatcherTimer _saveDebounceTimer;
    private readonly DispatcherTimer _dictationTimer;

    private NoteBlockViewModel? _dictatingBlock;
    private DateTime _dictationStartedAt;

    private NoteItem _note = new();
    private string _categoryBreadcrumb = "Kategorize Edilmemiş";
    private bool _isLoading;
    private bool _isDeleted;
    private bool _isDraft;
    private bool _hasUserModifiedDraft;
    private double _canvasWidth = 1400;
    private double _canvasHeight = 900;

    public string NoteId => _note.Id;
    public NoteItem CurrentNoteSnapshot => _note;
    public bool IsDraft => _isDraft;

    public string Title => string.IsNullOrWhiteSpace(_note.Title) ? "Başlıksız Not" : _note.Title;
    public string IconKey => _note.IconKey;
    public string ColorHex => _note.ColorHex;
    public string CategoryBreadcrumb { get => _categoryBreadcrumb; set => SetProperty(ref _categoryBreadcrumb, value); }
    public ItemStatus Status => _note.Status;
    public bool IsTask => _note.IsTask;
    public bool IsTaskCompleted => _note.IsTaskCompleted;
    public bool IsPinned => _note.IsPinned;
    public DateTime? DueDate => _note.DueDate;

    public double CanvasWidth { get => _canvasWidth; private set => SetProperty(ref _canvasWidth, value); }
    public double CanvasHeight { get => _canvasHeight; private set => SetProperty(ref _canvasHeight, value); }

    public string DueDateBadgeText => _note.DueDate.HasValue ? $"Hedef: {_note.DueDate.Value:dd.MM.yyyy}" : string.Empty;
    public string MaintenanceBadgeText => _note.NextCheckAt.HasValue ? $"Bakım: {_note.NextCheckAt.Value:dd.MM.yyyy}" : string.Empty;
    public string UpdatedAtText => _isDraft ? "Taslak (yazınca kaydedilir)" : $"Son kayıt: {_note.UpdatedAt:dd.MM.yyyy HH:mm}";

    public ObservableCollection<NoteBlockViewModel> Blocks { get; } = new();

    public ICommand OpenSettingsCommand { get; }
    public ICommand AddTextBlockCommand { get; }
    public ICommand AddChecklistBlockCommand { get; }
    public ICommand AddCodeBlockCommand { get; }
    public ICommand AddImageFileCommand { get; }
    public ICommand AddPdfFileCommand { get; }
    public ICommand AutoArrangeBlocksCommand { get; }
    public ICommand ExportMarkdownCommand { get; }
    public ICommand DeleteNoteCommand { get; }

    public NoteEditorViewModel(
        AjandaRepository repo,
        MediaService media,
        AppPaths paths,
        string noteId,
        Action<string> statusChanged,
        Action<string, string, string, string> tabHeaderUpdated,
        Action<NoteEditorViewModel> openSettingsCallback,
        Action<string> noteDeletedCallback,
        NoteItem? unsavedDraftNote = null,
        VoiceDictationService? voiceService = null)
    {
        _repo = repo;
        _media = media;
        _paths = paths;
        _statusChanged = statusChanged;
        _tabHeaderUpdated = tabHeaderUpdated;
        _openSettingsCallback = openSettingsCallback;
        _noteDeletedCallback = noteDeletedCallback;
        _voiceService = voiceService;

        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            SaveImmediately();
        };

        _dictationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _dictationTimer.Tick += (_, _) =>
        {
            if (_dictatingBlock != null && _dictatingBlock.IsDictating)
            {
                var elapsed = DateTime.Now - _dictationStartedAt;
                _dictatingBlock.DictationStatusLabel = $"● {(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
            }
        };

        OpenSettingsCommand = new RelayCommand(() => _openSettingsCallback(this));
        AddTextBlockCommand = new RelayCommand(() => AddBlockAtNextSpot(new NoteBlock { Type = BlockType.Text }));
        AddChecklistBlockCommand = new RelayCommand(() => AddBlockAtNextSpot(new NoteBlock
        {
            Type = BlockType.Checklist,
            ChecklistItems = new() { new() { Text = "" } }
        }));
        AddCodeBlockCommand = new RelayCommand(() => AddBlockAtNextSpot(new NoteBlock
        {
            Type = BlockType.Code,
            Language = "csharp",
            Content = ""
        }));
        AddImageFileCommand = new RelayCommand(AddImageFromFile);
        AddPdfFileCommand = new RelayCommand(AddPdfFromFile);
        AutoArrangeBlocksCommand = new RelayCommand(AutoArrangeBlocks);
        ExportMarkdownCommand = new RelayCommand(ExportMarkdown);
        DeleteNoteCommand = new RelayCommand(MoveNoteToTrash);

        if (unsavedDraftNote != null)
        {
            LoadDraft(unsavedDraftNote);
        }
        else
        {
            Load(noteId);
        }
    }

    private void LoadDraft(NoteItem draft)
    {
        _isLoading = true;
        try
        {
            _note = draft;
            _isDraft = true;
            _hasUserModifiedDraft = false;
            _isDeleted = false;
            UpdateCategoryBreadcrumb();

            Blocks.Clear();
            foreach (var b in _note.Blocks)
                Blocks.Add(WrapBlock(b));

            if (Blocks.Count == 0)
                Blocks.Add(WrapBlock(new NoteBlock { Type = BlockType.Text, Content = "", PosX = 24, PosY = 24, BlockWidth = 520 }));

            UpdateCanvasBounds();
            NotifyAllMeta();
            _statusChanged("Taslak (yazınca kaydedilir)");
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void Load(string noteId)
    {
        _isLoading = true;
        try
        {
            var found = _repo.GetNoteById(noteId, includeBlocks: true);
            if (found == null) return;
            _note = found;
            _isDraft = false;
            _isDeleted = _note.DeletedAt.HasValue;

            UpdateCategoryBreadcrumb();

            Blocks.Clear();
            var ordered = _note.Blocks.OrderBy(x => x.SortOrder).ToList();

            // Stagger legacy blocks that all share default (24,24)
            bool allStackedAtOrigin = ordered.Count > 1 && ordered.All(b => Math.Abs(b.PosX - 24) < 1 && Math.Abs(b.PosY - 24) < 1);
            double staggerY = 24;
            for (int i = 0; i < ordered.Count; i++)
            {
                var b = ordered[i];
                if (allStackedAtOrigin)
                {
                    b.PosX = 24;
                    b.PosY = staggerY;
                    staggerY += b.Type == BlockType.Code ? 220 : 175;
                }
                if (b.ZIndex == 0) b.ZIndex = i + 1;
                Blocks.Add(WrapBlock(b));
            }

            if (Blocks.Count == 0)
                Blocks.Add(WrapBlock(new NoteBlock { Type = BlockType.Text, Content = "", PosX = 24, PosY = 24, BlockWidth = 520, ZIndex = 1 }));

            // Separate any legacy overlapping blocks cleanly without moving non-overlapping ones
            foreach (var b in Blocks.OrderBy(x => x.PosY).ThenBy(x => x.PosX).ToList())
                EnsureBlockNotOverlapping(b);

            UpdateCanvasBounds();
            NotifyAllMeta();
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>True when this is a newly opened blank or template note that the user never edited or customized.</summary>
    public bool IsEffectivelyEmptyDraft() => _isDraft && !_hasUserModifiedDraft;

    public void ApplySettings(
        string title,
        string? categoryId,
        string iconKey,
        string colorHex,
        ItemStatus status,
        bool isTask,
        bool isTaskCompleted,
        bool isPinned,
        DateTime? dueDate,
        int? maintenanceIntervalDays,
        DateTime? maintenanceNextCheckAt)
    {
        if (_isDeleted) return;

        _note.Title = string.IsNullOrWhiteSpace(title) ? "Başlıksız Not" : title.Trim();
        _note.CategoryId = categoryId;
        _note.IconKey = iconKey;
        _note.ColorHex = colorHex;
        _note.Status = status;
        _note.IsTask = isTask;
        _note.IsTaskCompleted = isTask && isTaskCompleted;
        _note.IsPinned = isPinned;
        _note.DueDate = dueDate;
        _note.MaintenanceIntervalDays = maintenanceIntervalDays;
        _note.NextCheckAt = maintenanceNextCheckAt;

        _hasUserModifiedDraft = true;
        _isDraft = false; // Explicitly edited settings -> persist now
        UpdateCategoryBreadcrumb();
        SaveImmediately();
        _tabHeaderUpdated(_note.Id, Title, _note.IconKey, _note.ColorHex);
        NotifyAllMeta();
    }

    public void MoveNoteToTrash()
    {
        if (_isDeleted) return;
        _isDeleted = true;
        _saveDebounceTimer.Stop();

        if (_isDraft)
        {
            // Never saved to DB -> simply close tab without leaving trash clutter
            _statusChanged("Taslak iptal edildi");
            _noteDeletedCallback(_note.Id);
            return;
        }

        _note.DeletedAt = DateTime.Now;
        _repo.SoftDeleteNote(_note.Id);
        _statusChanged("Çöp kutusuna taşındı ✓");
        _noteDeletedCallback(_note.Id);
    }

    public void RefreshMetadataFromDb()
    {
        if (_isDeleted || _isDraft) return;
        var fresh = _repo.GetNoteById(_note.Id, includeBlocks: false);
        if (fresh == null || fresh.DeletedAt.HasValue)
        {
            _isDeleted = true;
            _saveDebounceTimer.Stop();
            return;
        }

        _note.Title = fresh.Title;
        _note.IconKey = fresh.IconKey;
        _note.ColorHex = fresh.ColorHex;
        _note.Status = fresh.Status;
        _note.IsTask = fresh.IsTask;
        _note.IsTaskCompleted = fresh.IsTaskCompleted;
        _note.IsPinned = fresh.IsPinned;
        _note.DueDate = fresh.DueDate;
        _note.MaintenanceIntervalDays = fresh.MaintenanceIntervalDays;
        _note.NextCheckAt = fresh.NextCheckAt;
        _note.LastCheckedAt = fresh.LastCheckedAt;
        _note.CategoryId = fresh.CategoryId;

        UpdateCategoryBreadcrumb();
        NotifyAllMeta();
    }

    public const double MinBlockGap = 12.0;
    private const double OverlapEpsilon = 0.5;

    public void BringBlockToFront(NoteBlockViewModel block)
    {
        var maxZ = Blocks.Count > 0 ? Blocks.Max(b => b.ZIndex) : 0;
        if (block.ZIndex < maxZ || maxZ == 0)
        {
            block.ZIndex = maxZ + 1;
        }
    }

    public static bool RectsOverlap(double x1, double y1, double w1, double h1, double x2, double y2, double w2, double h2, double gap = MinBlockGap)
        => x1 < x2 + w2 + gap - OverlapEpsilon &&
           x1 + w1 + gap - OverlapEpsilon > x2 &&
           y1 < y2 + h2 + gap - OverlapEpsilon &&
           y1 + h1 + gap - OverlapEpsilon > y2;

    public (double X, double Y) FindNonOverlappingMovePosition(
        NoteBlockViewModel moving,
        double targetX,
        double targetY,
        Func<NoteBlockViewModel, double>? heightLookup = null)
    {
        double GetH(NoteBlockViewModel b) => Math.Max(NoteBlockViewModel.MinBlockHeight, heightLookup?.Invoke(b) ?? b.EstimateHeight());

        double mw = moving.BlockWidth;
        double mh = GetH(moving);
        double tx = Math.Max(4, targetX);
        double ty = Math.Max(4, targetY);

        bool HasOverlap(double cx, double cy)
        {
            foreach (var o in Blocks)
            {
                if (ReferenceEquals(o, moving)) continue;
                if (RectsOverlap(cx, cy, mw, mh, o.PosX, o.PosY, o.BlockWidth, GetH(o)))
                    return true;
            }
            return false;
        }

        if (!HasOverlap(tx, ty))
            return (tx, ty);

        // Try sliding smoothly along X only or Y only
        if (!HasOverlap(tx, moving.PosY))
            return (tx, moving.PosY);
        if (!HasOverlap(moving.PosX, ty))
            return (moving.PosX, ty);

        // Build clean adjacent candidates around all overlapping obstacles (lets user pass cleanly to the other side!)
        var candidates = new List<(double X, double Y)>();
        foreach (var o in Blocks)
        {
            if (ReferenceEquals(o, moving)) continue;
            double ox = o.PosX, oy = o.PosY, ow = o.BlockWidth, oh = GetH(o);
            if (!RectsOverlap(tx, ty, mw, mh, ox, oy, ow, oh)) continue;

            candidates.Add((ox + ow + MinBlockGap, ty));
            if (ox - mw - MinBlockGap >= 4) candidates.Add((ox - mw - MinBlockGap, ty));
            candidates.Add((tx, oy + oh + MinBlockGap));
            if (oy - mh - MinBlockGap >= 4) candidates.Add((tx, oy - mh - MinBlockGap));
        }

        (double X, double Y)? best = null;
        double bestDistSq = double.MaxValue;
        foreach (var c in candidates)
        {
            double cx = Math.Max(4, c.X);
            double cy = Math.Max(4, c.Y);
            if (HasOverlap(cx, cy)) continue;
            double dx = cx - tx;
            double dy = cy - ty;
            double distSq = dx * dx + dy * dy;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = (cx, cy);
            }
        }

        return best ?? (moving.PosX, moving.PosY);
    }

    public (double Width, double Height) ClampNonOverlappingResize(
        NoteBlockViewModel resizing,
        double targetW,
        double targetH,
        Func<NoteBlockViewModel, double>? heightLookup = null)
    {
        double GetH(NoteBlockViewModel b) => Math.Max(NoteBlockViewModel.MinBlockHeight, heightLookup?.Invoke(b) ?? b.EstimateHeight());

        double w = Math.Clamp(targetW, NoteBlockViewModel.MinBlockWidth, NoteBlockViewModel.MaxBlockWidth);
        double h = Math.Clamp(targetH, NoteBlockViewModel.MinBlockHeight, NoteBlockViewModel.MaxBlockHeight);
        double rx = resizing.PosX;
        double ry = resizing.PosY;

        foreach (var o in Blocks)
        {
            if (ReferenceEquals(o, resizing)) continue;
            double ox = o.PosX, oy = o.PosY, ow = o.BlockWidth, oh = GetH(o);

            // Block sits directly to the right with vertical band overlap -> clamp right edge
            if (ry < oy + oh + MinBlockGap - OverlapEpsilon && ry + h + MinBlockGap - OverlapEpsilon > oy && ox >= rx + NoteBlockViewModel.MinBlockWidth)
            {
                double maxW = ox - rx - MinBlockGap;
                if (maxW >= NoteBlockViewModel.MinBlockWidth)
                    w = Math.Min(w, maxW);
            }

            // Block sits directly below with horizontal band overlap -> clamp bottom edge
            if (rx < ox + ow + MinBlockGap - OverlapEpsilon && rx + w + MinBlockGap - OverlapEpsilon > ox && oy >= ry + NoteBlockViewModel.MinBlockHeight)
            {
                double maxH = oy - ry - MinBlockGap;
                if (maxH >= NoteBlockViewModel.MinBlockHeight)
                    h = Math.Min(h, maxH);
            }
        }

        // Final safeguard against corner-diagonal intrusion
        foreach (var o in Blocks)
        {
            if (ReferenceEquals(o, resizing)) continue;
            if (RectsOverlap(rx, ry, w, h, o.PosX, o.PosY, o.BlockWidth, GetH(o)))
            {
                return (resizing.BlockWidth, GetH(resizing));
            }
        }

        return (w, h);
    }

    public void EnsureBlockNotOverlapping(NoteBlockViewModel target, Func<NoteBlockViewModel, double>? heightLookup = null)
    {
        double GetH(NoteBlockViewModel b) => Math.Max(NoteBlockViewModel.MinBlockHeight, heightLookup?.Invoke(b) ?? b.EstimateHeight());
        double mw = target.BlockWidth;
        double mh = GetH(target);

        for (int iter = 0; iter < 30; iter++)
        {
            NoteBlockViewModel? blocker = null;
            foreach (var o in Blocks)
            {
                if (ReferenceEquals(o, target)) continue;
                if (RectsOverlap(target.PosX, target.PosY, mw, mh, o.PosX, o.PosY, o.BlockWidth, GetH(o)))
                {
                    blocker = o;
                    break;
                }
            }
            if (blocker == null) break;
            target.PosY = blocker.PosY + GetH(blocker) + MinBlockGap;
        }
    }

    public void CommitBlockLayoutChange()
    {
        UpdateCanvasBounds();
        if (_isDraft)
        {
            _hasUserModifiedDraft = true;
            _isDraft = false;
            OnPropertyChanged(nameof(UpdatedAtText));
        }
        ScheduleSave();
    }

    private void AutoArrangeBlocks()
    {
        double y = 24;
        int z = 1;
        foreach (var b in Blocks.OrderBy(x => x.PosY).ThenBy(x => x.PosX))
        {
            b.PosX = 24;
            b.PosY = y;
            b.ZIndex = z++;
            y += b.EstimateHeight() + 20;
        }
        UpdateCanvasBounds();
        if (!_isDraft || !IsEffectivelyEmptyDraft())
            SaveImmediately();
    }

    private double _viewportWidth = 1400;
    private double _viewportHeight = 820;

    public void UpdateViewportSize(double width, double height)
    {
        _viewportWidth = Math.Max(600, width);
        _viewportHeight = Math.Max(400, height);
        UpdateCanvasBounds();
    }

    private void UpdateCanvasBounds()
    {
        double maxRight = _viewportWidth;
        double maxBottom = _viewportHeight;
        foreach (var b in Blocks)
        {
            maxRight = Math.Max(maxRight, b.PosX + b.BlockWidth + 280);
            maxBottom = Math.Max(maxBottom, b.PosY + b.EstimateHeight() + 340);
        }
        CanvasWidth = maxRight;
        CanvasHeight = maxBottom;
    }

    private void UpdateCategoryBreadcrumb()
    {
        var catMap = _repo.GetAllCategories().ToDictionary(c => c.Id);
        CategoryBreadcrumb = _note.CategoryId != null && catMap.ContainsKey(_note.CategoryId)
            ? AjandaRepository.BuildCategoryPath(_note.CategoryId, catMap)
            : "Kategorize Edilmemiş";
    }

    private void NotifyAllMeta()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(IconKey));
        OnPropertyChanged(nameof(ColorHex));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(IsTask));
        OnPropertyChanged(nameof(IsTaskCompleted));
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(DueDate));
        OnPropertyChanged(nameof(DueDateBadgeText));
        OnPropertyChanged(nameof(MaintenanceBadgeText));
        OnPropertyChanged(nameof(UpdatedAtText));
    }

    private NoteBlockViewModel WrapBlock(NoteBlock block) =>
        new(block, _media, _paths, OnBlockContentChanged, OnBlockLayoutChanged, DeleteBlock, b => _ = ToggleBlockDictationAsync(b));

    public async Task ToggleBlockDictationAsync(NoteBlockViewModel block)
    {
        if (_voiceService == null || block.IsDictationBusy) return;

        // If this block is already recording -> stop & transcribe
        if (block.IsDictating)
        {
            _dictationTimer.Stop();
            block.IsDictating = false;
            block.IsDictationBusy = true;
            block.DictationStatusLabel = "Yazıya dökülüyor...";
            _statusChanged("Ses yazıya dökülüyor (Whisper)...");

            try
            {
                var result = await _voiceService.StopAndTranscribeAsync();
                if (result.Success && !string.IsNullOrWhiteSpace(result.Text))
                {
                    block.InsertDictatedText(result.Text);
                    SaveImmediately();
                    _statusChanged("Sesli not eklendi ✓");
                }
                else
                {
                    _statusChanged(result.ErrorMessage ?? "Ses algılanamadı");
                }
            }
            finally
            {
                block.IsDictationBusy = false;
                block.DictationStatusLabel = string.Empty;
                if (_dictatingBlock == block) _dictatingBlock = null;
            }
            return;
        }

        // If another block was recording, cancel it first
        if (_dictatingBlock != null && _dictatingBlock != block)
        {
            _dictationTimer.Stop();
            _voiceService.CancelRecording();
            _dictatingBlock.IsDictating = false;
            _dictatingBlock.DictationStatusLabel = string.Empty;
            _dictatingBlock = null;
        }

        // Ensure offline Whisper model is downloaded
        var modelKind = _voiceService.SelectedModel;
        if (!_voiceService.IsModelDownloaded(modelKind))
        {
            var sizeLabel = VoiceDictationService.GetModelApproxSizeLabel(modelKind);
            var modelName = VoiceDictationService.GetModelDisplayName(modelKind);
            var confirm = System.Windows.MessageBox.Show(
                $"Çevrimdışı Türkçe ses tanıma modeli henüz indirilmedi:\n{modelName}\n\n" +
                $"Şimdi tek seferlik indirilsin mi ({sizeLabel})? İndirildikten sonra internet olmadan çalışır.",
                "Yerel Whisper Ses Modeli",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Question);

            if (confirm != System.Windows.MessageBoxResult.Yes) return;

            block.IsDictationBusy = true;
            block.DictationStatusLabel = "Model %0";
            _statusChanged("Whisper modeli indiriliyor... %0");

            try
            {
                var progress = new Progress<double>(pct =>
                {
                    var rounded = (int)Math.Round(pct);
                    block.DictationStatusLabel = $"Model %{rounded}";
                    _statusChanged($"Whisper modeli indiriliyor... %{rounded}");
                });
                await _voiceService.DownloadModelAsync(modelKind, progress);
                _statusChanged("Whisper modeli hazır ✓");
            }
            catch (Exception ex)
            {
                block.DictationStatusLabel = string.Empty;
                _statusChanged("Model indirilemedi");
                System.Windows.MessageBox.Show(
                    $"Whisper modeli indirilemedi: {ex.Message}",
                    "İndirme Hatası",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }
            finally
            {
                block.IsDictationBusy = false;
            }
        }

        // Start microphone recording
        try
        {
            _voiceService.StartRecording();
            _dictatingBlock = block;
            _dictationStartedAt = DateTime.Now;
            block.IsDictating = true;
            block.DictationStatusLabel = "● 00:00";
            _dictationTimer.Start();
            _statusChanged("Dinleniyor... Durdurmak için mikrofona tekrar bas");
        }
        catch (Exception ex)
        {
            block.IsDictating = false;
            block.DictationStatusLabel = string.Empty;
            _statusChanged("Mikrofon başlatılamadı");
            System.Windows.MessageBox.Show(
                ex.Message,
                "Mikrofon Hatası",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Warning);
        }
    }

    private void OnBlockContentChanged()
    {
        if (_isLoading || _isDeleted) return;
        if (_isDraft)
        {
            // For a blank single-text draft, wait until at least one non-whitespace char is typed
            if (Blocks.Count == 1 && Blocks[0].Type == BlockType.Text &&
                string.Equals(_note.Title?.Trim(), "Yeni Not", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(Blocks[0].Content))
            {
                return;
            }
            _hasUserModifiedDraft = true;
            _isDraft = false;
            OnPropertyChanged(nameof(UpdatedAtText));
        }
        ScheduleSave();
    }

    private void OnBlockLayoutChanged()
    {
        if (_isLoading || _isDeleted) return;
        UpdateCanvasBounds();
    }

    private void AddBlockAtNextSpot(NoteBlock block)
    {
        double nextY = 24;
        if (Blocks.Count > 0)
        {
            nextY = Blocks.Max(b => b.PosY + b.EstimateHeight()) + 20;
        }
        block.PosX = 24;
        block.PosY = nextY;
        block.BlockWidth = NoteBlockViewModel.GetDefaultWidth(block.Type);
        block.ZIndex = (Blocks.Count > 0 ? Blocks.Max(b => b.ZIndex) : 0) + 1;

        var wrapped = WrapBlock(block);
        Blocks.Add(wrapped);
        EnsureBlockNotOverlapping(wrapped);
        _hasUserModifiedDraft = true;
        _isDraft = false;
        UpdateCanvasBounds();
        SaveImmediately();
    }

    private void DeleteBlock(NoteBlockViewModel block)
    {
        Blocks.Remove(block);
        if (Blocks.Count == 0)
            Blocks.Add(WrapBlock(new NoteBlock { Type = BlockType.Text, Content = "", PosX = 24, PosY = 24, BlockWidth = 520, ZIndex = 1 }));
        UpdateCanvasBounds();
        if (!_isDraft) SaveImmediately();
    }

    public bool TryPasteImageFromClipboard()
    {
        var relPath = _media.SaveClipboardImage();
        if (string.IsNullOrEmpty(relPath)) return false;

        AddBlockAtNextSpot(new NoteBlock
        {
            Type = BlockType.Image,
            ImageRelativePath = relPath,
            ImageCaption = $"Ekran görüntüsü ({DateTime.Now:dd.MM.yyyy HH:mm})"
        });
        _statusChanged("Görsel Media/ klasörüne kaydedildi ✓");
        return true;
    }

    private static readonly HashSet<string> SupportedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"
    };

    public int AttachDroppedFiles(IEnumerable<string> filePaths, double dropX, double dropY)
    {
        int added = 0;
        double offsetX = Math.Max(4, dropX);
        double offsetY = Math.Max(4, dropY);

        foreach (var path in filePaths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
            var ext = Path.GetExtension(path);

            if (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                var relPath = _media.SavePdfFromFile(path);
                if (!string.IsNullOrEmpty(relPath))
                {
                    AddBlockAtPosition(new NoteBlock
                    {
                        Type = BlockType.Pdf,
                        Content = Path.GetFileName(path),
                        ImageRelativePath = relPath,
                        ImageCaption = ""
                    }, offsetX, offsetY);
                    offsetX += 24;
                    offsetY += 24;
                    added++;
                }
            }
            else if (SupportedImageExtensions.Contains(ext))
            {
                var relPath = _media.SaveImageFromFile(path);
                if (!string.IsNullOrEmpty(relPath))
                {
                    AddBlockAtPosition(new NoteBlock
                    {
                        Type = BlockType.Image,
                        ImageRelativePath = relPath,
                        ImageCaption = Path.GetFileNameWithoutExtension(path)
                    }, offsetX, offsetY);
                    offsetX += 24;
                    offsetY += 24;
                    added++;
                }
            }
        }

        if (added > 0)
            _statusChanged(added == 1 ? "Dosya Media/ klasörüne eklendi ✓" : $"{added} dosya Media/ klasörüne eklendi ✓");

        return added;
    }

    private void AddBlockAtPosition(NoteBlock block, double posX, double posY)
    {
        block.PosX = Math.Max(4, Math.Round(posX / 4.0) * 4.0);
        block.PosY = Math.Max(4, Math.Round(posY / 4.0) * 4.0);
        block.BlockWidth = NoteBlockViewModel.GetDefaultWidth(block.Type);
        block.ZIndex = (Blocks.Count > 0 ? Blocks.Max(b => b.ZIndex) : 0) + 1;

        var wrapped = WrapBlock(block);
        Blocks.Add(wrapped);
        EnsureBlockNotOverlapping(wrapped);
        _hasUserModifiedDraft = true;
        _isDraft = false;
        UpdateCanvasBounds();
        SaveImmediately();
    }

    private void AddPdfFromFile()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "PDF Belgesi Seç",
            Filter = "PDF Dosyaları (*.pdf)|*.pdf",
            Multiselect = true
        };
        if (dlg.ShowDialog() == true)
        {
            foreach (var file in dlg.FileNames)
            {
                var relPath = _media.SavePdfFromFile(file);
                if (!string.IsNullOrEmpty(relPath))
                {
                    AddBlockAtNextSpot(new NoteBlock
                    {
                        Type = BlockType.Pdf,
                        Content = Path.GetFileName(file),
                        ImageRelativePath = relPath,
                        ImageCaption = ""
                    });
                }
            }
            _statusChanged("PDF Media/ klasörüne kaydedildi ✓");
        }
    }

    private void AddImageFromFile()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Görsel Seç",
            Filter = "Görsel Dosyaları|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif"
        };
        if (dlg.ShowDialog() == true)
        {
            var relPath = _media.SaveImageFromFile(dlg.FileName);
            if (!string.IsNullOrEmpty(relPath))
            {
                AddBlockAtNextSpot(new NoteBlock
                {
                    Type = BlockType.Image,
                    ImageRelativePath = relPath,
                    ImageCaption = Path.GetFileNameWithoutExtension(dlg.FileName)
                });
            }
        }
    }

    public void ExportMarkdown()
    {
        if (!_isDraft || !IsEffectivelyEmptyDraft())
            SaveImmediately();
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Markdown Olarak Dışa Aktar",
            Filter = "Markdown Dosyası (*.md)|*.md",
            FileName = SanitizeFileName(_note.Title) + ".md"
        };
        if (dlg.ShowDialog() == true)
        {
            _note.Blocks = Blocks.Select((b, i) => b.ToModel(_note.Id, i)).ToList();
            var md = MarkdownExportService.ExportNoteToMarkdown(_note, CategoryBreadcrumb);
            File.WriteAllText(dlg.FileName, md);
            _statusChanged("Markdown dışa aktarıldı ✓");
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return string.IsNullOrEmpty(clean) ? "not" : clean;
    }

    private void ScheduleSave()
    {
        if (_isLoading || _isDeleted) return;
        if (_isDraft && IsEffectivelyEmptyDraft()) return;
        _statusChanged("Kaydediliyor...");
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    public void SaveImmediately()
    {
        if (_isLoading || _isDeleted || _note.DeletedAt.HasValue) return;
        if (_isDraft && IsEffectivelyEmptyDraft()) return;

        _isDraft = false;
        _saveDebounceTimer.Stop();
        _note.Blocks = Blocks.Select((b, i) => b.ToModel(_note.Id, i)).ToList();
        _repo.SaveNote(_note, saveBlocks: true);
        OnPropertyChanged(nameof(UpdatedAtText));
        _statusChanged("Kaydedildi ✓");
    }
}
