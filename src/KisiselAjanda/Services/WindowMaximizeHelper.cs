using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace KisiselAjanda.Services;

/// <summary>
/// Configures modern Windows 10/11 DWM dark chrome + proper maximize bounds:
/// 1) Enables DWM dark frame & rounded corners so legacy Win32 classic buttons never paint on Aero Snap or taskbar hover.
/// 2) Suppresses legacy non-client GDI repaint on WM_NCACTIVATE.
/// 3) Respects taskbar work area AND leaves a 2px reveal strip when taskbar is auto-hidden
///    so auto-hide pops up smoothly AND Windows Focus Assist allows Toast notifications when maximized.
/// </summary>
public static class WindowMaximizeHelper
{
    private const int WM_GETMINMAXINFO = 0x0024;
    private const int WM_NCACTIVATE = 0x0086;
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

    public static void Attach(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            ApplyDwmDarkFrame(handle);
            HwndSource.FromHwnd(handle)?.AddHook(WndProc);
        };
    }

    private static void ApplyDwmDarkFrame(IntPtr hwnd)
    {
        try
        {
            int darkMode = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

            int cornerPref = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

            // Subtle dark slate border (#252F42 in COLORREF 0x00BBGGRR)
            int borderColor = 0x00422F25;
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows versions where attribute is unsupported
        }
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO)
        {
            ApplyMinMaxInfo(hwnd, lParam);
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == WM_NCACTIVATE)
        {
            // Passing -1 as lParam updates activation state WITHOUT letting DefWindowProc
            // paint legacy Win32 classic titlebar buttons or divider lines over custom WindowChrome.
            handled = true;
            return DefWindowProc(hwnd, msg, wParam, new IntPtr(-1));
        }

        return IntPtr.Zero;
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

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
