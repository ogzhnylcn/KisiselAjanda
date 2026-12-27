using System.Windows;
using System.Windows.Media;
using KisiselAjanda.Models;

namespace KisiselAjanda.Services;

/// <summary>
/// Manages live switching between Kömür &amp; Kâğıt Dark and Light themes without restarting.
/// Updates WPF merged color dictionaries, live mutable status badge brushes, and DWM window frames.
/// </summary>
public static class ThemeManager
{
    private const string DarkColorsUri = "pack://application:,,,/KisiselAjanda;component/Themes/CharcoalDarkColors.xaml";
    private const string LightColorsUri = "pack://application:,,,/KisiselAjanda;component/Themes/CharcoalLightColors.xaml";

    private static ResourceDictionary? _activePaletteDict;

    [ThreadStatic]
    private static Dictionary<ItemStatus, SolidColorBrush>? _statusFgBrushes;

    [ThreadStatic]
    private static Dictionary<ItemStatus, SolidColorBrush>? _statusBgBrushes;

    public static AppThemeMode CurrentTheme { get; private set; } = AppThemeMode.Dark;
    public static bool IsDark => CurrentTheme == AppThemeMode.Dark;

    public static event Action<AppThemeMode>? ThemeChanged;

    public static void ApplyTheme(AppThemeMode mode)
    {
        CurrentTheme = mode;

        var app = System.Windows.Application.Current;
        if (app != null)
        {
            void ApplyOnUi()
            {
                var uri = new Uri(mode == AppThemeMode.Light ? LightColorsUri : DarkColorsUri, UriKind.Absolute);
                var newPalette = new ResourceDictionary { Source = uri };

                if (_activePaletteDict != null)
                {
                    app.Resources.MergedDictionaries.Remove(_activePaletteDict);
                }
                else
                {
                    // Remove any statically-declared palette dictionary from App.xaml
                    var existing = app.Resources.MergedDictionaries
                        .FirstOrDefault(d => d.Source != null &&
                            (d.Source.OriginalString.Contains("CharcoalDarkColors", StringComparison.OrdinalIgnoreCase) ||
                             d.Source.OriginalString.Contains("CharcoalLightColors", StringComparison.OrdinalIgnoreCase)));
                    if (existing != null)
                        app.Resources.MergedDictionaries.Remove(existing);
                }

                // Append last so WPF DynamicResource lookup gives it highest priority
                app.Resources.MergedDictionaries.Add(newPalette);
                _activePaletteDict = newPalette;

                UpdateStatusBrushesInPlace(mode);

                foreach (Window w in app.Windows)
                {
                    WindowMaximizeHelper.ApplyDwmTheme(w, mode == AppThemeMode.Dark);
                }

                ThemeChanged?.Invoke(mode);
            }

            if (app.Dispatcher.CheckAccess())
                ApplyOnUi();
            else
                app.Dispatcher.Invoke(ApplyOnUi);
        }
        else
        {
            ThemeChanged?.Invoke(mode);
        }
    }

    public static SolidColorBrush GetStatusForegroundBrush(ItemStatus status)
    {
        _statusFgBrushes ??= new Dictionary<ItemStatus, SolidColorBrush>();
        if (!_statusFgBrushes.TryGetValue(status, out var brush))
        {
            brush = new SolidColorBrush(ParseColor(GetStatusForegroundHex(status, CurrentTheme)));
            _statusFgBrushes[status] = brush;
        }
        return brush;
    }

    public static SolidColorBrush GetStatusBackgroundBrush(ItemStatus status)
    {
        _statusBgBrushes ??= new Dictionary<ItemStatus, SolidColorBrush>();
        if (!_statusBgBrushes.TryGetValue(status, out var brush))
        {
            brush = new SolidColorBrush(ParseColor(GetStatusBackgroundHex(status, CurrentTheme)));
            _statusBgBrushes[status] = brush;
        }
        return brush;
    }

    private static void UpdateStatusBrushesInPlace(AppThemeMode mode)
    {
        if (_statusFgBrushes != null)
        {
            foreach (var kv in _statusFgBrushes)
                kv.Value.Color = ParseColor(GetStatusForegroundHex(kv.Key, mode));
        }

        if (_statusBgBrushes != null)
        {
            foreach (var kv in _statusBgBrushes)
                kv.Value.Color = ParseColor(GetStatusBackgroundHex(kv.Key, mode));
        }
    }

    public static string GetStatusForegroundHex(ItemStatus status, AppThemeMode mode)
    {
        if (mode == AppThemeMode.Light)
        {
            return status switch
            {
                ItemStatus.InProgress => "#B65031",
                ItemStatus.Maintenance => "#265F92",
                ItemStatus.Idea => "#6F46A8",
                ItemStatus.Deferred => "#A33D6B",
                ItemStatus.Completed => "#246D4A",
                ItemStatus.Cancelled => "#6E6D68",
                _ => "#8C8B84"
            };
        }

        return status switch
        {
            ItemStatus.InProgress => "#D97757",
            ItemStatus.Maintenance => "#6FA8DC",
            ItemStatus.Idea => "#B08CE2",
            ItemStatus.Deferred => "#D985A8",
            ItemStatus.Completed => "#5BB98B",
            ItemStatus.Cancelled => "#96958F",
            _ => "#706F6A"
        };
    }

    public static string GetStatusBackgroundHex(ItemStatus status, AppThemeMode mode)
    {
        if (mode == AppThemeMode.Light)
        {
            return status switch
            {
                ItemStatus.InProgress => "#F9ECE7",
                ItemStatus.Maintenance => "#E6F0FA",
                ItemStatus.Idea => "#F1EAF9",
                ItemStatus.Deferred => "#FAEAF1",
                ItemStatus.Completed => "#E7F4EC",
                ItemStatus.Cancelled => "#EEEDE8",
                _ => "#EEEDE8"
            };
        }

        return status switch
        {
            ItemStatus.InProgress => "#33221C",
            ItemStatus.Maintenance => "#1B2836",
            ItemStatus.Idea => "#282035",
            ItemStatus.Deferred => "#331E28",
            ItemStatus.Completed => "#192E24",
            ItemStatus.Cancelled => "#272725",
            _ => "#272725"
        };
    }

    private static System.Windows.Media.Color ParseColor(string hex)
        => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
}
