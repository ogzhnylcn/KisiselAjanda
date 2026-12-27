using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using KisiselAjanda.Data;
using KisiselAjanda.Models;

namespace KisiselAjanda.ViewModels;

public class DashboardProjectRow : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public bool IsCategory { get; init; }
    public string Title { get; init; } = string.Empty;
    public string CategoryTag { get; init; } = string.Empty;
    public string IconKey { get; init; } = "file-text";
    public string ColorHex { get; init; } = "#D97757";
    public ItemStatus Status { get; init; } = ItemStatus.InProgress;
    public DateTime? DueDate { get; init; }
}

public class DashboardWidgetState : ObservableObject
{
    public const int TotalColumns = 24;
    public const int MinColumnSpan = 5;
    public const double MinWidthRatio = 0.18;
    public const double MinPixelWidth = 220.0;
    public const double Gutter = 12.0;
    public const double VerticalSnap = 16.0;
    public const double MinHeight = 144.0;
    public const double MaxHeight = 960.0;
    public const double CollapsedHeight = 52.0;

    private double _xRatio;
    private double _widthRatio = 0.5;
    private double _posY;
    private double _height = 288;
    private bool _isHidden;
    private bool _isCollapsed;
    private int _zIndex = 1;
    private int _count;
    private double _pixelLeft;
    private double _pixelWidth = 420;

    public string WidgetId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string CompactLabel { get; init; } = string.Empty;
    public string AccentHex { get; init; } = "#D97757";

    public double XRatio
    {
        get => _xRatio;
        set
        {
            var clamped = Math.Clamp(value, 0.0, Math.Max(0.0, 1.0 - _widthRatio));
            if (SetProperty(ref _xRatio, clamped))
                OnPropertyChanged(nameof(Column));
        }
    }

    public double WidthRatio
    {
        get => _widthRatio;
        set
        {
            var clamped = Math.Clamp(value, MinWidthRatio, 1.0);
            if (SetProperty(ref _widthRatio, clamped))
            {
                if (_xRatio + _widthRatio > 1.0)
                    XRatio = Math.Max(0.0, 1.0 - _widthRatio);
                OnPropertyChanged(nameof(ColumnSpan));
            }
        }
    }

    public int Column
    {
        get => (int)Math.Round(_xRatio * TotalColumns);
        set
        {
            var clamped = Math.Clamp(value, 0, Math.Max(0, TotalColumns - ColumnSpan));
            XRatio = clamped / (double)TotalColumns;
        }
    }

    public int ColumnSpan
    {
        get => Math.Clamp((int)Math.Round(_widthRatio * TotalColumns), MinColumnSpan, TotalColumns);
        set
        {
            var clamped = Math.Clamp(value, MinColumnSpan, TotalColumns);
            WidthRatio = clamped / (double)TotalColumns;
        }
    }

    public double PosY
    {
        get => _posY;
        set => SetProperty(ref _posY, Math.Max(0, Math.Round(value, 1)));
    }

    public double Height
    {
        get => _height;
        set
        {
            var clamped = Math.Clamp(Math.Round(value, 1), MinHeight, MaxHeight);
            if (SetProperty(ref _height, clamped))
                OnPropertyChanged(nameof(RenderHeight));
        }
    }

    public bool IsHidden
    {
        get => _isHidden;
        set
        {
            if (SetProperty(ref _isHidden, value))
                OnPropertyChanged(nameof(IsVisible));
        }
    }

    public bool IsVisible => !_isHidden;

    public bool IsCollapsed
    {
        get => _isCollapsed;
        set
        {
            if (SetProperty(ref _isCollapsed, value))
            {
                OnPropertyChanged(nameof(IsExpanded));
                OnPropertyChanged(nameof(RenderHeight));
            }
        }
    }

    public bool IsExpanded => !_isCollapsed;
    public double RenderHeight => _isCollapsed ? CollapsedHeight : _height;

    public int ZIndex
    {
        get => _zIndex;
        set => SetProperty(ref _zIndex, value);
    }

    public int Count
    {
        get => _count;
        set => SetProperty(ref _count, value);
    }

    public double PixelLeft
    {
        get => _pixelLeft;
        private set => SetProperty(ref _pixelLeft, value);
    }

    public double PixelWidth
    {
        get => _pixelWidth;
        private set => SetProperty(ref _pixelWidth, value);
    }

    public void SetPixelPosition(double leftPx, double canvasWidth)
    {
        var cw = Math.Max(640, canvasWidth);
        var maxLeft = Math.Max(0, cw - PixelWidth);
        var clampedLeft = Math.Clamp(leftPx, 0, maxLeft);
        _xRatio = clampedLeft / cw;
        PixelLeft = Math.Round(clampedLeft, 1);
        OnPropertyChanged(nameof(XRatio));
        OnPropertyChanged(nameof(Column));
    }

    public void SetPixelWidth(double widthPx, double canvasWidth)
    {
        var cw = Math.Max(640, canvasWidth);
        var maxCardW = Math.Max(MinPixelWidth, cw - PixelLeft);
        var clampedCardW = Math.Clamp(widthPx, MinPixelWidth, maxCardW);
        bool flushRight = PixelLeft + clampedCardW >= cw - 2;
        var slotW = flushRight ? (cw - PixelLeft) : Math.Min(cw - PixelLeft, clampedCardW + Gutter);
        _widthRatio = Math.Clamp(slotW / cw, MinWidthRatio, 1.0 - _xRatio);
        PixelWidth = Math.Round(clampedCardW, 1);
        OnPropertyChanged(nameof(WidthRatio));
        OnPropertyChanged(nameof(ColumnSpan));
    }

    public void UpdatePixelBounds(double canvasWidth)
    {
        var effectiveCanvas = Math.Max(640, canvasWidth);
        var rawLeft = Math.Round(_xRatio * effectiveCanvas, 1);
        bool flushRight = _xRatio + _widthRatio >= 0.995;
        double effectiveGutter = flushRight ? 0 : Gutter;
        var rawWidth = Math.Max(MinPixelWidth, Math.Round(_widthRatio * effectiveCanvas, 1) - effectiveGutter);
        if (rawLeft + rawWidth > effectiveCanvas)
            rawLeft = Math.Max(0, effectiveCanvas - rawWidth);
        PixelLeft = rawLeft;
        PixelWidth = Math.Min(rawWidth, effectiveCanvas - rawLeft);
    }

    public void ApplyFromModel(DashboardWidgetLayout model)
    {
        if (model.WidthRatio > 0 && model.XRatio >= 0)
        {
            WidthRatio = model.WidthRatio;
            XRatio = model.XRatio;
        }
        else
        {
            ColumnSpan = model.ColumnSpan > 0 ? model.ColumnSpan : 12;
            Column = model.Column;
        }
        PosY = model.PosY;
        Height = model.Height >= MinHeight ? model.Height : 288;
        IsHidden = model.IsHidden;
        IsCollapsed = model.IsCollapsed;
        ZIndex = model.ZIndex > 0 ? model.ZIndex : 1;
    }

    public DashboardWidgetLayout ToModel() => new()
    {
        WidgetId = WidgetId,
        Column = Column,
        ColumnSpan = ColumnSpan,
        XRatio = Math.Round(XRatio, 5),
        WidthRatio = Math.Round(WidthRatio, 5),
        PosY = PosY,
        Height = Height,
        IsHidden = IsHidden,
        IsCollapsed = IsCollapsed,
        ZIndex = ZIndex
    };
}

public class DashboardViewModel : ObservableObject
{
    public const string ActiveWidgetId = "active";
    public const string MaintenanceWidgetId = "maintenance";
    public const string PaymentsWidgetId = "payments";
    public const string PinnedWidgetId = "pinned";

    private static readonly CultureInfo TrCulture = new("tr-TR");
    private static readonly StringComparer TrComparer = StringComparer.Create(TrCulture, ignoreCase: true);

    private readonly AjandaRepository _repo;
    private readonly SettingsStore? _settingsStore;
    private readonly Action<string, bool> _openItemCallback;
    private readonly Action _openPaymentsCallback;
    private readonly Action _addPaymentCallback;

    private string _todayHeaderText = string.Empty;
    private int _activeProjectCount;
    private int _maintenanceDueCount;
    private int _upcomingPaymentCount;
    private int _completedCount;
    private string _monthlyTotalText = string.Empty;
    private string _monthlyRemainingHint = string.Empty;

    private bool _isEditMode;
    private bool _showStatsBar = true;
    private double _canvasViewportWidth = 1040;
    private double _canvasHeight = 680;

    public string TodayHeaderText { get => _todayHeaderText; set => SetProperty(ref _todayHeaderText, value); }
    public int ActiveProjectCount { get => _activeProjectCount; set => SetProperty(ref _activeProjectCount, value); }
    public int MaintenanceDueCount { get => _maintenanceDueCount; set => SetProperty(ref _maintenanceDueCount, value); }
    public int UpcomingPaymentCount { get => _upcomingPaymentCount; set => SetProperty(ref _upcomingPaymentCount, value); }
    public int CompletedCount { get => _completedCount; set => SetProperty(ref _completedCount, value); }
    public string MonthlyTotalText { get => _monthlyTotalText; set => SetProperty(ref _monthlyTotalText, value); }
    public string MonthlyRemainingHint { get => _monthlyRemainingHint; set => SetProperty(ref _monthlyRemainingHint, value); }

    public bool IsEditMode
    {
        get => _isEditMode;
        set
        {
            if (SetProperty(ref _isEditMode, value))
            {
                OnPropertyChanged(nameof(IsNotEditMode));
                OnPropertyChanged(nameof(HasHiddenWidgets));
            }
        }
    }

    public bool IsNotEditMode => !_isEditMode;

    public bool ShowStatsBar
    {
        get => _showStatsBar;
        set
        {
            if (SetProperty(ref _showStatsBar, value))
            {
                OnPropertyChanged(nameof(StatsToggleButtonText));
                SaveLayoutToSettings();
            }
        }
    }

    public string StatsToggleButtonText => ShowStatsBar ? "Üst Sayaçlar: Görünür" : "Üst Sayaçlar: Gizli";

    public double CanvasViewportWidth
    {
        get => _canvasViewportWidth;
        private set => SetProperty(ref _canvasViewportWidth, value);
    }

    public double CanvasHeight
    {
        get => _canvasHeight;
        private set => SetProperty(ref _canvasHeight, value);
    }

    // The 4 customizable proportional snap-grid Dashboard cards (Swiss Studio accent palette)
    public DashboardWidgetState ActiveWidget { get; } = new()
    {
        WidgetId = ActiveWidgetId,
        Title = "Aktif Projeler & Görevler",
        CompactLabel = "Aktif Proje",
        AccentHex = "#EB4D2D"
    };

    public DashboardWidgetState MaintenanceWidget { get; } = new()
    {
        WidgetId = MaintenanceWidgetId,
        Title = "Güncelleme Kontrolü Gelenler",
        CompactLabel = "Kontrol Bekleyen",
        AccentHex = "#DF9F49"
    };

    public DashboardWidgetState PaymentsWidget { get; } = new()
    {
        WidgetId = PaymentsWidgetId,
        Title = "Yaklaşan Ödemeler & Abonelikler",
        CompactLabel = "Yaklaşan Ödeme",
        AccentHex = "#7CA6D1"
    };

    public DashboardWidgetState PinnedWidget { get; } = new()
    {
        WidgetId = PinnedWidgetId,
        Title = "Sabitlenenler",
        CompactLabel = "Sabitlenen",
        AccentHex = "#5BB98B"
    };

    public IReadOnlyList<DashboardWidgetState> AllWidgets { get; }
    public ObservableCollection<DashboardWidgetState> HiddenWidgets { get; } = new();
    public bool HasHiddenWidgets => HiddenWidgets.Count > 0;

    public ObservableCollection<DashboardProjectRow> ActiveItems { get; } = new();
    public ObservableCollection<MaintenanceDueItem> MaintenanceDueItems { get; } = new();
    public ObservableCollection<PaymentItem> UpcomingPayments { get; } = new();
    public ObservableCollection<PinnedShortcutViewModel> PinnedShortcuts { get; } = new();

    public ICommand OpenProjectRowCommand { get; }
    public ICommand MarkMaintenanceUpToDateCommand { get; }
    public ICommand MarkMaintenanceNeedsUpdateCommand { get; }
    public ICommand OpenMaintenanceItemCommand { get; }
    public ICommand MarkPaymentPaidCommand { get; }
    public ICommand OpenPaymentsTabCommand { get; }
    public ICommand AddPaymentCommand { get; }
    public ICommand OpenPinnedCommand { get; }

    public ICommand ToggleEditModeCommand { get; }
    public ICommand SaveEditModeCommand { get; }
    public ICommand ResetLayoutCommand { get; }
    public ICommand ToggleStatsBarCommand { get; }
    public ICommand ToggleWidgetCollapsedCommand { get; }
    public ICommand HideWidgetCommand { get; }
    public ICommand ShowWidgetCommand { get; }

    public DashboardViewModel(
        AjandaRepository repo,
        Action<string, bool> openItemCallback,
        Action openPaymentsCallback,
        Action addPaymentCallback,
        SettingsStore? settingsStore = null)
    {
        _repo = repo;
        _settingsStore = settingsStore;
        _openItemCallback = openItemCallback;
        _openPaymentsCallback = openPaymentsCallback;
        _addPaymentCallback = addPaymentCallback;

        AllWidgets = new[] { ActiveWidget, MaintenanceWidget, PaymentsWidget, PinnedWidget };

        OpenProjectRowCommand = new RelayCommand<DashboardProjectRow>(row =>
        {
            if (row != null) _openItemCallback(row.Id, row.IsCategory);
        });

        MarkMaintenanceUpToDateCommand = new RelayCommand<MaintenanceDueItem>(item =>
        {
            if (item == null) return;
            _repo.MarkMaintenanceUpToDate(item.Id, item.IsCategory);
        });

        MarkMaintenanceNeedsUpdateCommand = new RelayCommand<MaintenanceDueItem>(item =>
        {
            if (item == null) return;
            _repo.MarkMaintenanceNeedsUpdate(item.Id, item.IsCategory);
        });

        OpenMaintenanceItemCommand = new RelayCommand<MaintenanceDueItem>(item =>
        {
            if (item != null) _openItemCallback(item.Id, item.IsCategory);
        });

        MarkPaymentPaidCommand = new RelayCommand<PaymentItem>(pay =>
        {
            if (pay == null) return;
            _repo.MarkPaymentPaid(pay.Id);
        });

        OpenPaymentsTabCommand = new RelayCommand(() => _openPaymentsCallback());
        AddPaymentCommand = new RelayCommand(() => _addPaymentCallback());
        OpenPinnedCommand = new RelayCommand<PinnedShortcutViewModel>(pin =>
        {
            if (pin != null) _openItemCallback(pin.Id, pin.IsCategory);
        });

        ToggleEditModeCommand = new RelayCommand(() => IsEditMode = !IsEditMode);
        SaveEditModeCommand = new RelayCommand(() =>
        {
            SaveLayoutToSettings();
            IsEditMode = false;
        });
        ResetLayoutCommand = new RelayCommand(ResetLayoutToDefault);
        ToggleStatsBarCommand = new RelayCommand(() => ShowStatsBar = !ShowStatsBar);
        ToggleWidgetCollapsedCommand = new RelayCommand<string>(ToggleWidgetCollapsed);
        HideWidgetCommand = new RelayCommand<string>(HideWidget);
        ShowWidgetCommand = new RelayCommand<string>(ShowWidget);

        ReloadLayoutFromSettings();
        Refresh();
    }

    public static List<DashboardWidgetLayout> CreateDefaultLayouts() => new()
    {
        new() { WidgetId = ActiveWidgetId, Column = 0, ColumnSpan = 14, PosY = 0, Height = 288, ZIndex = 1 },
        new() { WidgetId = MaintenanceWidgetId, Column = 14, ColumnSpan = 10, PosY = 0, Height = 288, ZIndex = 2 },
        new() { WidgetId = PaymentsWidgetId, Column = 0, ColumnSpan = 14, PosY = 304, Height = 288, ZIndex = 3 },
        new() { WidgetId = PinnedWidgetId, Column = 14, ColumnSpan = 10, PosY = 304, Height = 208, ZIndex = 4 }
    };

    public DashboardWidgetState? GetWidget(string? widgetId)
        => AllWidgets.FirstOrDefault(w => string.Equals(w.WidgetId, widgetId, StringComparison.OrdinalIgnoreCase));

    public void ReloadLayoutFromSettings()
    {
        var defaults = CreateDefaultLayouts().ToDictionary(x => x.WidgetId);
        var settings = _settingsStore?.Load();
        _showStatsBar = settings?.ShowDashboardStats ?? true;
        OnPropertyChanged(nameof(ShowStatsBar));
        OnPropertyChanged(nameof(StatsToggleButtonText));

        var savedMap = (settings?.DashboardLayout ?? new List<DashboardWidgetLayout>())
            .Where(x => !string.IsNullOrWhiteSpace(x.WidgetId))
            .GroupBy(x => x.WidgetId)
            .ToDictionary(g => g.Key, g => g.Last());

        foreach (var w in AllWidgets)
        {
            if (savedMap.TryGetValue(w.WidgetId, out var saved))
                w.ApplyFromModel(saved);
            else if (defaults.TryGetValue(w.WidgetId, out var def))
                w.ApplyFromModel(def);
        }

        SyncHiddenWidgetsList();
        RecalculateWidgetBounds();

        // Close any stale vertical gaps left by previously saved collapsed or hidden cards
        bool compactedOnLoad = false;
        foreach (var w in AllWidgets.Where(x => x.IsCollapsed || x.IsHidden).OrderBy(x => x.PosY))
        {
            if (CompactVerticalGapsAfterShrink(w, w.PosY + w.Height))
                compactedOnLoad = true;
        }
        if (compactedOnLoad)
        {
            RecalculateWidgetBounds();
            SaveLayoutToSettings();
        }
    }

    public void ResetLayoutToDefault()
    {
        var defaults = CreateDefaultLayouts().ToDictionary(x => x.WidgetId);
        foreach (var w in AllWidgets)
            w.ApplyFromModel(defaults[w.WidgetId]);

        _showStatsBar = true;
        OnPropertyChanged(nameof(ShowStatsBar));
        OnPropertyChanged(nameof(StatsToggleButtonText));
        SyncHiddenWidgetsList();
        RecalculateWidgetBounds();
        SaveLayoutToSettings();
    }

    public void UpdateViewportWidth(double availableWidth)
    {
        if (availableWidth < 100) return; // Ignore transient 0px layout passes when switching tabs
        var clamped = Math.Clamp(availableWidth, 640, 1520);
        if (Math.Abs(clamped - _canvasViewportWidth) > 0.5)
        {
            CanvasViewportWidth = clamped;
            RecalculateWidgetBounds();
        }
    }

    public void UpdateCanvasHeight()
    {
        double maxBottom = 560;
        foreach (var w in AllWidgets)
        {
            if (w.IsVisible)
                maxBottom = Math.Max(maxBottom, w.PosY + w.RenderHeight + 48);
        }
        CanvasHeight = maxBottom;
    }

    public void RecalculateWidgetBounds()
    {
        double maxBottom = 560;
        foreach (var w in AllWidgets)
        {
            w.UpdatePixelBounds(_canvasViewportWidth);
            if (w.IsVisible)
                maxBottom = Math.Max(maxBottom, w.PosY + w.RenderHeight + 48);
        }
        CanvasHeight = maxBottom;
    }

    public void BringWidgetToFront(DashboardWidgetState widget)
    {
        var maxZ = AllWidgets.Max(w => w.ZIndex);
        if (widget.ZIndex < maxZ || maxZ == 0)
            widget.ZIndex = maxZ + 1;
    }

    public const double WidgetGapX = 12.0;
    public const double WidgetGapY = 16.0;
    private const double OverlapEpsilon = 1.0;

    public static bool WidgetsOverlap(double x1, double y1, double w1, double h1, double x2, double y2, double w2, double h2)
        => x1 < x2 + w2 + WidgetGapX - OverlapEpsilon &&
           x1 + w1 + WidgetGapX - OverlapEpsilon > x2 &&
           y1 < y2 + h2 + WidgetGapY - OverlapEpsilon &&
           y1 + h1 + WidgetGapY - OverlapEpsilon > y2;

    private static bool HorizontalBandsOverlap(double x1, double w1, double x2, double w2)
        => x1 < x2 + w2 - OverlapEpsilon && x1 + w1 - OverlapEpsilon > x2;

    public (double X, double Y) FindNonOverlappingMovePosition(DashboardWidgetState moving, double targetX, double targetY)
    {
        double cw = CanvasViewportWidth;
        double mw = moving.PixelWidth;
        double mh = moving.RenderHeight;
        double maxX = Math.Max(0, cw - mw);
        double tx = Math.Clamp(targetX, 0, maxX);
        double ty = Math.Max(0, targetY);

        bool HasOverlap(double cx, double cy)
        {
            foreach (var o in AllWidgets)
            {
                if (ReferenceEquals(o, moving) || !o.IsVisible) continue;
                if (WidgetsOverlap(cx, cy, mw, mh, o.PixelLeft, o.PosY, o.PixelWidth, o.RenderHeight))
                    return true;
            }
            return false;
        }

        if (!HasOverlap(tx, ty))
            return (tx, ty);

        // Smooth single-axis sliding when brushing against another card
        if (!HasOverlap(tx, moving.PosY))
            return (tx, moving.PosY);
        if (!HasOverlap(moving.PixelLeft, ty))
            return (moving.PixelLeft, ty);

        // Clean adjacent candidates around blocking card(s) so user can pass smoothly around cards
        var candidates = new List<(double X, double Y)>();
        foreach (var o in AllWidgets)
        {
            if (ReferenceEquals(o, moving) || !o.IsVisible) continue;
            double ox = o.PixelLeft, oy = o.PosY, ow = o.PixelWidth, oh = o.RenderHeight;
            if (!WidgetsOverlap(tx, ty, mw, mh, ox, oy, ow, oh)) continue;

            if (ox + ow + WidgetGapX <= maxX) candidates.Add((ox + ow + WidgetGapX, ty));
            if (ox - mw - WidgetGapX >= 0) candidates.Add((ox - mw - WidgetGapX, ty));
            candidates.Add((tx, oy + oh + WidgetGapY));
            if (oy - mh - WidgetGapY >= 0) candidates.Add((tx, oy - mh - WidgetGapY));
        }

        (double X, double Y)? best = null;
        double bestDistSq = double.MaxValue;
        foreach (var c in candidates)
        {
            double cx = Math.Clamp(c.X, 0, maxX);
            double cy = Math.Max(0, c.Y);
            if (HasOverlap(cx, cy)) continue;
            double dx = cx - tx;
            double dy = cy - ty;
            double dSq = dx * dx + dy * dy;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = (cx, cy);
            }
        }

        return best ?? (moving.PixelLeft, moving.PosY);
    }

    public (double Width, double Height) ClampNonOverlappingResize(DashboardWidgetState resizing, double targetW, double targetH)
    {
        double cw = CanvasViewportWidth;
        double maxW = Math.Max(DashboardWidgetState.MinPixelWidth, cw - resizing.PixelLeft);
        double w = Math.Clamp(targetW, DashboardWidgetState.MinPixelWidth, maxW);
        double h = resizing.IsCollapsed
            ? resizing.RenderHeight
            : Math.Clamp(targetH, DashboardWidgetState.MinHeight, DashboardWidgetState.MaxHeight);
        double rx = resizing.PixelLeft;
        double ry = resizing.PosY;

        foreach (var o in AllWidgets)
        {
            if (ReferenceEquals(o, resizing) || !o.IsVisible) continue;
            double ox = o.PixelLeft, oy = o.PosY, ow = o.PixelWidth, oh = o.RenderHeight;

            if (ry < oy + oh + WidgetGapY - OverlapEpsilon && ry + h + WidgetGapY - OverlapEpsilon > oy && ox >= rx + DashboardWidgetState.MinPixelWidth)
            {
                double allowedW = ox - rx - WidgetGapX;
                if (allowedW >= DashboardWidgetState.MinPixelWidth)
                    w = Math.Min(w, allowedW);
            }

            if (!resizing.IsCollapsed && rx < ox + ow + WidgetGapX - OverlapEpsilon && rx + w + WidgetGapX - OverlapEpsilon > ox && oy >= ry + DashboardWidgetState.MinHeight)
            {
                double allowedH = oy - ry - WidgetGapY;
                if (allowedH >= DashboardWidgetState.MinHeight)
                    h = Math.Min(h, allowedH);
            }
        }

        foreach (var o in AllWidgets)
        {
            if (ReferenceEquals(o, resizing) || !o.IsVisible) continue;
            if (WidgetsOverlap(rx, ry, w, h, o.PixelLeft, o.PosY, o.PixelWidth, o.RenderHeight))
                return (resizing.PixelWidth, resizing.RenderHeight);
        }

        return (w, h);
    }

    /// <summary>
    /// Pushes overlapping widgets cleanly downward when a widget expands or is un-hidden so cards never overlap.
    /// </summary>
    public void ResolveOverlapsPushingDown(DashboardWidgetState anchor)
    {
        if (!anchor.IsVisible) return;
        for (int pass = 0; pass < 8; pass++)
        {
            bool movedAny = false;
            var ordered = AllWidgets.Where(x => x.IsVisible).OrderBy(x => x.PosY).ToList();
            foreach (var target in ordered)
            {
                if (ReferenceEquals(target, anchor)) continue;
                foreach (var blocker in ordered)
                {
                    if (ReferenceEquals(blocker, target)) continue;
                    if (!WidgetsOverlap(target.PixelLeft, target.PosY, target.PixelWidth, target.RenderHeight,
                                        blocker.PixelLeft, blocker.PosY, blocker.PixelWidth, blocker.RenderHeight))
                        continue;

                    // Keep anchor stationary; push the lower (or non-anchor) card down
                    if (ReferenceEquals(blocker, anchor) || blocker.PosY <= target.PosY)
                    {
                        double requiredY = blocker.PosY + blocker.RenderHeight + WidgetGapY;
                        if (requiredY > target.PosY + 0.5)
                        {
                            target.PosY = requiredY;
                            movedAny = true;
                        }
                    }
                }
            }
            if (!movedAny) break;
        }
    }

    /// <summary>
    /// Pulls widgets cleanly upward to close empty vertical gaps when a card above them is collapsed or hidden.
    /// </summary>
    private bool CompactVerticalGapsAfterShrink(DashboardWidgetState shrunkOrHidden, double previousBottom)
    {
        bool movedAny = false;
        var freedZones = new List<(double Left, double Width, double MinTop)>
        {
            (shrunkOrHidden.PixelLeft, shrunkOrHidden.PixelWidth,
             shrunkOrHidden.IsHidden ? shrunkOrHidden.PosY : shrunkOrHidden.PosY + DashboardWidgetState.CollapsedHeight)
        };

        var candidates = AllWidgets
            .Where(o => o.IsVisible && !ReferenceEquals(o, shrunkOrHidden) && o.PosY > shrunkOrHidden.PosY + 1)
            .OrderBy(o => o.PosY)
            .ToList();

        foreach (var card in candidates)
        {
            bool beneathFreedZone = freedZones.Any(z =>
                card.PosY >= z.MinTop - 4 &&
                HorizontalBandsOverlap(card.PixelLeft, card.PixelWidth, z.Left, z.Width));
            if (!beneathFreedZone) continue;

            double ceiling = 0;
            foreach (var above in AllWidgets)
            {
                if (!above.IsVisible || ReferenceEquals(above, card)) continue;
                if (above.PosY >= card.PosY) continue;
                if (HorizontalBandsOverlap(card.PixelLeft, card.PixelWidth, above.PixelLeft, above.PixelWidth))
                {
                    ceiling = Math.Max(ceiling, above.PosY + above.RenderHeight + WidgetGapY);
                }
            }

            if (ceiling < card.PosY - 0.5)
            {
                card.PosY = ceiling;
                movedAny = true;
                freedZones.Add((card.PixelLeft, card.PixelWidth, card.PosY + card.RenderHeight));
            }
        }

        return movedAny;
    }

    public void ToggleWidgetCollapsed(string? widgetId)
    {
        var w = GetWidget(widgetId);
        if (w == null) return;

        double oldBottom = w.PosY + w.RenderHeight;
        bool willCollapse = !w.IsCollapsed;
        w.IsCollapsed = willCollapse;

        if (willCollapse)
            CompactVerticalGapsAfterShrink(w, oldBottom);
        else
            ResolveOverlapsPushingDown(w);

        RecalculateWidgetBounds();
        SaveLayoutToSettings();
    }

    public void HideWidget(string? widgetId)
    {
        var w = GetWidget(widgetId);
        if (w == null) return;

        double oldBottom = w.PosY + w.RenderHeight;
        w.IsHidden = true;
        CompactVerticalGapsAfterShrink(w, oldBottom);
        SyncHiddenWidgetsList();
        RecalculateWidgetBounds();
        SaveLayoutToSettings();
    }

    public void ShowWidget(string? widgetId)
    {
        var w = GetWidget(widgetId);
        if (w == null) return;

        w.IsHidden = false;
        BringWidgetToFront(w);
        ResolveOverlapsPushingDown(w);
        SyncHiddenWidgetsList();
        RecalculateWidgetBounds();
        SaveLayoutToSettings();
    }

    public void SaveLayoutToSettings()
    {
        if (_settingsStore == null) return;
        var s = _settingsStore.Load();
        s.ShowDashboardStats = ShowStatsBar;
        s.DashboardLayout = AllWidgets.Select(w => w.ToModel()).ToList();
        _settingsStore.Save(s);
    }

    private void SyncHiddenWidgetsList()
    {
        HiddenWidgets.Clear();
        foreach (var w in AllWidgets.Where(x => x.IsHidden))
            HiddenWidgets.Add(w);
        OnPropertyChanged(nameof(HasHiddenWidgets));
    }

    public void Refresh()
    {
        var today = DateTime.Today;
        TodayHeaderText = today.ToString("d MMMM yyyy, dddd", TrCulture);

        var categories = _repo.GetAllCategories();
        var catMap = categories.ToDictionary(c => c.Id);
        var notes = _repo.GetAllNotes();
        var payments = _repo.GetAllPayments();

        var activeRows = new List<DashboardProjectRow>();

        foreach (var cat in categories)
        {
            bool include = cat.Status is ItemStatus.InProgress or ItemStatus.Maintenance or ItemStatus.Idea
                || (cat.Status == ItemStatus.Deferred && (!cat.DueDate.HasValue || cat.DueDate.Value.Date <= today.AddDays(14)));
            if (!include) continue;

            var tag = "Kategori";
            if (cat.ParentId != null && catMap.TryGetValue(cat.ParentId, out var parent))
                tag = parent.Name.Split(' ')[0];

            activeRows.Add(new DashboardProjectRow
            {
                Id = cat.Id,
                IsCategory = true,
                Title = cat.Name,
                CategoryTag = tag,
                IconKey = cat.IconKey,
                ColorHex = cat.ColorHex,
                Status = cat.Status,
                DueDate = cat.DueDate
            });
        }

        foreach (var note in notes)
        {
            if (note.Status is ItemStatus.Completed or ItemStatus.Cancelled) continue;
            if (note.IsTask && note.IsTaskCompleted) continue;

            bool include = note.Status is ItemStatus.InProgress or ItemStatus.Maintenance or ItemStatus.Idea
                || (note.Status == ItemStatus.Deferred && (!note.DueDate.HasValue || note.DueDate.Value.Date <= today.AddDays(14)))
                || (note.IsTask && !note.IsTaskCompleted);

            if (!include) continue;

            var tag = "Kategorisiz";
            if (note.CategoryId != null && catMap.TryGetValue(note.CategoryId, out var c))
            {
                var top = c;
                while (top.ParentId != null && catMap.TryGetValue(top.ParentId, out var p))
                    top = p;
                tag = top.Name.Split(' ')[0];
            }

            activeRows.Add(new DashboardProjectRow
            {
                Id = note.Id,
                IsCategory = false,
                Title = string.IsNullOrWhiteSpace(note.Title) ? "Başlıksız Not" : note.Title,
                CategoryTag = tag,
                IconKey = note.IconKey,
                ColorHex = note.ColorHex,
                Status = note.Status == ItemStatus.None ? ItemStatus.InProgress : note.Status,
                DueDate = note.DueDate
            });
        }

        ActiveItems.Clear();
        foreach (var r in activeRows
            .OrderBy(x => x.Status.GetSortPriority())
            .ThenBy(x => x.DueDate ?? DateTime.MaxValue)
            .Take(10))
        {
            ActiveItems.Add(r);
        }

        // Maintenance Due
        var dueList = _repo.GetMaintenanceDueItems();
        MaintenanceDueItems.Clear();
        foreach (var m in dueList) MaintenanceDueItems.Add(m);

        // Upcoming Payments
        var unpaidPayments = payments.Where(p => !p.IsPaid).OrderBy(p => p.DueDate).ToList();
        UpcomingPayments.Clear();
        foreach (var p in unpaidPayments.Take(5)) UpcomingPayments.Add(p);

        var cycleDay = _settingsStore != null ? Math.Clamp(_settingsStore.Load().PaymentCycleStartDay, 1, 28) : 1;
        var (cycleStart, cycleEnd) = AjandaRepository.GetPaymentCycleRange(today, cycleDay);
        var (monthTotal, monthRemaining) = _repo.GetCurrentMonthPaymentTotals(cycleDay, today);
        string periodPrefix;
        if (cycleDay == 1)
        {
            var monthName = TrCulture.DateTimeFormat.GetMonthName(today.Month);
            periodPrefix = char.ToUpper(monthName[0], TrCulture) + monthName[1..];
        }
        else
        {
            periodPrefix = $"{cycleStart.ToString("d MMM", TrCulture)} – {cycleEnd.ToString("d MMM", TrCulture)}";
        }
        MonthlyTotalText = $"{periodPrefix} Toplam Ödeme: {monthTotal:N0} TL";
        MonthlyRemainingHint = monthRemaining != monthTotal
            ? $"Kalan: {monthRemaining:N0} TL"
            : string.Empty;

        // Pinned shortcuts (sorted A-Z)
        PinnedShortcuts.Clear();
        foreach (var c in categories.Where(x => x.IsPinned).OrderBy(x => x.Name, TrComparer))
        {
            PinnedShortcuts.Add(new PinnedShortcutViewModel
            {
                Id = c.Id,
                IsCategory = true,
                Title = c.Name,
                IconKey = c.IconKey,
                ColorHex = c.ColorHex,
                Status = c.Status
            });
        }
        foreach (var n in notes.Where(x => x.IsPinned).OrderBy(x => x.Title, TrComparer))
        {
            PinnedShortcuts.Add(new PinnedShortcutViewModel
            {
                Id = n.Id,
                IsCategory = false,
                Title = string.IsNullOrWhiteSpace(n.Title) ? "Başlıksız Not" : n.Title,
                IconKey = n.IconKey,
                ColorHex = n.ColorHex,
                Status = n.Status
            });
        }

        // Top 4 counters + compact pill widget counts
        ActiveProjectCount = notes.Count(n => n.Status is ItemStatus.InProgress or ItemStatus.Maintenance)
            + categories.Count(c => c.Status is ItemStatus.InProgress or ItemStatus.Maintenance);
        MaintenanceDueCount = dueList.Count;
        UpcomingPaymentCount = unpaidPayments.Count(p => p.DaysUntilDue <= 30);
        CompletedCount = notes.Count(n => n.Status == ItemStatus.Completed || (n.IsTask && n.IsTaskCompleted))
            + categories.Count(c => c.Status == ItemStatus.Completed);

        ActiveWidget.Count = ActiveItems.Count;
        MaintenanceWidget.Count = MaintenanceDueCount;
        PaymentsWidget.Count = UpcomingPaymentCount;
        PinnedWidget.Count = PinnedShortcuts.Count;
    }
}
