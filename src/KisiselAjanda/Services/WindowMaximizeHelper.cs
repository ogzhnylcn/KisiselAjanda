using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace KisiselAjanda.Services;

/// <summary>
/// Configures modern Windows 10/11 DWM frame (Dark &amp; Light theme aware) and exact maximize bounds:
/// 1) Enables DWM dark/light frame &amp; rounded corners so legacy Win32 chrome never paints over WindowChrome.
/// 2) Suppresses legacy non-client GDI repaint on WM_NCACTIVATE.
/// 3) Respects taskbar work area AND measures exact physical window-vs-work-area overhang when maximized
///    so custom WindowChrome content never clips underneath the Windows taskbar at any DPI or monitor setup.
/// </summary>
public static class WindowMaximizeHelper
{
    private const int WM_GETMINMAXINFO = 0x0024;
    private const int WM_NCACTIVATE = 0x0086;
    private const int WM_WINDOWPOSCHANGED = 0x0047;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_ROUND = 2;

    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
    private const uint ABM_GETSTATE = 0x00000004;
    private const uint ABM_GETTASKBARPOS = 0x00000005;
    private const int ABS_AUTOHIDE = 0x0000001;
    private const uint ABE_LEFT = 0;
    private const uint ABE_TOP = 1;
    private const uint ABE_RIGHT = 2;
    private const uint ABE_BOTTOM = 3;

    public static void Attach(Window window, Action<Thickness>? onMaximizedInsetChanged = null)
    {
        void RefreshInset()
        {
            if (onMaximizedInsetChanged == null) return;
            onMaximizedInsetChanged(ComputeMaximizedInset(window));
        }

        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            ApplyDwmTheme(handle, ThemeManager.IsDark);
            HwndSource.FromHwnd(handle)?.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (msg == WM_GETMINMAXINFO)
                {
                    ApplyMinMaxInfo(hwnd, lParam);
                    handled = true;
                    return IntPtr.Zero;
                }

                if (msg == WM_NCACTIVATE)
                {
                    handled = true;
                    return DefWindowProc(hwnd, msg, wParam, new IntPtr(-1));
                }

                if (msg == WM_WINDOWPOSCHANGED && onMaximizedInsetChanged != null)
                {
                    window.Dispatcher.BeginInvoke(RefreshInset);
                }

                return IntPtr.Zero;
            });
            RefreshInset();
        };

        window.StateChanged += (_, _) => window.Dispatcher.BeginInvoke(RefreshInset);
        window.SizeChanged += (_, _) =>
        {
            if (window.WindowState == WindowState.Maximized)
                RefreshInset();
        };
    }

    public static void ApplyDwmTheme(Window window, bool isDark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
            ApplyDwmTheme(handle, isDark);
    }

    private static void ApplyDwmTheme(IntPtr hwnd, bool isDark)
    {
        try
        {
            int darkMode = isDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

            int cornerPref = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

            // İsviçre Stüdyo subtle border in COLORREF (0x00BBGGRR):
            // Dark: #2B2B27 -> 0x00272B2B | Light: #CBC7BB -> 0x00BBC7CB
            int borderColor = isDark ? 0x00272B2B : 0x00BBC7CB;
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows versions where attribute is unsupported
        }
    }

    /// <summary>
    /// Computes the exact DIP inset needed on the root container when maximized so the client
    /// content aligns flush with the monitor work area and never hides beneath the taskbar.
    /// </summary>
    public static Thickness ComputeMaximizedInset(Window window)
    {
        if (window.WindowState != WindowState.Maximized)
            return new Thickness(0);

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
            return new Thickness(0);

        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
            return new Thickness(0);

        var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo))
            return new Thickness(0);

        var rcWork = monitorInfo.rcWork;
        var dpi = VisualTreeHelper.GetDpi(window);
        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        // Measure the actual screen coordinates of the WPF client surface (exact area where RootBorder renders)
        RECT surfaceRect;
        if (GetClientRect(hwnd, out var rcClient))
        {
            var topLeft = new POINT { X = rcClient.Left, Y = rcClient.Top };
            var bottomRight = new POINT { X = rcClient.Right, Y = rcClient.Bottom };
            if (ClientToScreen(hwnd, ref topLeft) && ClientToScreen(hwnd, ref bottomRight))
            {
                surfaceRect = new RECT
                {
                    Left = topLeft.X,
                    Top = topLeft.Y,
                    Right = bottomRight.X,
                    Bottom = bottomRight.Y
                };
            }
            else if (!GetWindowRect(hwnd, out surfaceRect))
            {
                return new Thickness(0);
            }
        }
        else if (!GetWindowRect(hwnd, out surfaceRect))
        {
            return new Thickness(0);
        }

        double left = Math.Max(0, rcWork.Left - surfaceRect.Left) / scaleX;
        double top = Math.Max(0, rcWork.Top - surfaceRect.Top) / scaleY;
        double right = Math.Max(0, surfaceRect.Right - rcWork.Right) / scaleX;
        double bottom = Math.Max(0, surfaceRect.Bottom - rcWork.Bottom) / scaleY;

        return new Thickness(Math.Ceiling(left), Math.Ceiling(top), Math.Ceiling(right), Math.Ceiling(bottom));
    }

    private static void ApplyMinMaxInfo(IntPtr hwnd, IntPtr lParam)
    {
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);

        if (monitor != IntPtr.Zero)
        {
            var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(monitor, ref monitorInfo))
            {
                var rcWork = monitorInfo.rcWork;
                var rcMonitor = monitorInfo.rcMonitor;

                int x = rcWork.Left - rcMonitor.Left;
                int y = rcWork.Top - rcMonitor.Top;
                int width = rcWork.Right - rcWork.Left;
                int height = rcWork.Bottom - rcWork.Top;

                bool workCoversFullMonitor =
                    rcWork.Left == rcMonitor.Left &&
                    rcWork.Top == rcMonitor.Top &&
                    rcWork.Right == rcMonitor.Right &&
                    rcWork.Bottom == rcMonitor.Bottom;

                if (workCoversFullMonitor || IsTaskbarAutoHide())
                {
                    var edge = GetTaskbarEdge();
                    const int revealGap = 2;
                    switch (edge)
                    {
                        case ABE_TOP:
                            y += revealGap;
                            height = Math.Max(200, height - revealGap);
                            break;
                        case ABE_LEFT:
                            x += revealGap;
                            width = Math.Max(200, width - revealGap);
                            break;
                        case ABE_RIGHT:
                            width = Math.Max(200, width - revealGap);
                            break;
                        default: // ABE_BOTTOM
                            height = Math.Max(200, height - revealGap);
                            break;
                    }
                }

                mmi.ptMaxPosition.X = x;
                mmi.ptMaxPosition.Y = y;
                mmi.ptMaxSize.X = width;
                mmi.ptMaxSize.Y = height;
            }
        }

        Marshal.StructureToPtr(mmi, lParam, true);
    }

    private static bool IsTaskbarAutoHide()
    {
        try
        {
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
            var state = SHAppBarMessage(ABM_GETSTATE, ref abd);
            return ((int)state & ABS_AUTOHIDE) != 0;
        }
        catch
        {
            return false;
        }
    }

    private static uint GetTaskbarEdge()
    {
        try
        {
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
            if (SHAppBarMessage(ABM_GETTASKBARPOS, ref abd) != IntPtr.Zero)
                return abd.uEdge;
        }
        catch { }
        return ABE_BOTTOM;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public int lParam;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetClientRect(IntPtr hwnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ClientToScreen(IntPtr hwnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
