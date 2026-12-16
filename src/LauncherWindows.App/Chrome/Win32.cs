using System.Runtime.InteropServices;
using LauncherWindows.Core.Layout;

namespace LauncherWindows.App.Chrome;

#pragma warning disable SYSLIB1054

internal static class Win32
{
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_ROUND = 2;
    private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(nint hwnd);

    private const uint WM_NCCALCSIZE = 0x0083;
    private const uint WM_GETMINMAXINFO = 0x0024;

    /// <summary>Byte offset of MINMAXINFO.ptMinTrackSize.</summary>
    private const int MinTrackSizeOffset = 24;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;

    private delegate nint SubclassProc(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint refData);

    // Delegates must outlive the windows they are attached to.
    private static readonly SubclassProc FramelessProc = OnFramelessMessage;

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint refData);

    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref uint value, int size);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;
    private const int SM_SWAPBUTTON = 23;

    /// <summary>Whether the primary mouse button is physically held down right now (honours swapped buttons).</summary>
    public static bool IsPrimaryButtonDown() =>
        (GetAsyncKeyState(GetSystemMetrics(SM_SWAPBUTTON) != 0 ? VK_RBUTTON : VK_LBUTTON) & 0x8000) != 0;

    public static PointI CursorPosition() => GetCursorPos(out var p) ? new PointI(p.X, p.Y) : default;

    /// <summary>
    /// Makes the whole window client area and lifts the minimum window size. The overlapped presenter keeps a thin dialog frame (and
    /// re-applies it if the style is changed), so instead of fighting the style we report no non-client
    /// area: the glass content covers the window and DWM still rounds the corners.
    /// </summary>
    public static void MakeFrameless(nint hwnd)
    {
        SetWindowSubclass(hwnd, FramelessProc, 1, 0);
        SetWindowPos(hwnd, 0, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    private static nint OnFramelessMessage(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint refData)
    {
        switch (msg)
        {
            case WM_NCCALCSIZE when wParam != 0:
                return 0;
            case WM_GETMINMAXINFO:
                // Windows otherwise enforces a ~136 px minimum width, too wide for a vertical dock.
                var result = DefSubclassProc(hwnd, msg, wParam, lParam);
                Marshal.WriteInt32(lParam, MinTrackSizeOffset, 1);
                Marshal.WriteInt32(lParam, MinTrackSizeOffset + 4, 1);
                return result;
            default:
                return DefSubclassProc(hwnd, msg, wParam, lParam);
        }
    }

    /// <summary>Windows 11 rounded corners; the XAML border draws the outline so DWM's own border is turned off.</summary>
    public static void ApplyRoundedCorners(nint hwnd)
    {
        var round = (uint)DWMWCP_ROUND;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(uint));
        var none = DWMWA_COLOR_NONE;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref none, sizeof(uint));
    }
}
