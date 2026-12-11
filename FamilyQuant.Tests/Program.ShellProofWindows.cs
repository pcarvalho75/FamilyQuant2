using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static T OffscreenProofWindow<T>(T window) where T : Window
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000;
        window.Top = -30000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        return window;
    }

    private static bool HasProofWindowPlacement(Window window)
    {
        if (window.ShowActivated || window.ShowInTaskbar || window.WindowStartupLocation != WindowStartupLocation.Manual) return false;
        IntPtr handle = new WindowInteropHelper(window).Handle;
        // Before Show, verify the requested placement. Once created, verify the native window:
        // at 150% DPI Windows clamps -45000 physical pixels to -32768, changing WPF's Left/Top.
        return handle == IntPtr.Zero ? window.Left == -30000 && window.Top == -30000
            : GetWindowRect(handle, out var rectangle) && rectangle.Right < -10000 && rectangle.Bottom < -10000;
    }

    private static string ProofWindowPlacementDetail(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        string native = handle != IntPtr.Zero && GetWindowRect(handle, out var rectangle)
            ? $"{rectangle.Left},{rectangle.Top},{rectangle.Right},{rectangle.Bottom}" : "no HWND";
        return FormattableString.Invariant($"WPF={window.Left:R},{window.Top:R}; DPI={dpi.DpiScaleX:R},{dpi.DpiScaleY:R}; native={native}; ShowActivated={window.ShowActivated}; ShowInTaskbar={window.ShowInTaskbar}; startup={window.WindowStartupLocation}; active={window.IsActive}; foreground={handle != IntPtr.Zero && GetForegroundWindow() == handle}");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProofWindowRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out ProofWindowRect rectangle);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    private static int ShellProofWindowChecks(string[] args, string workDir)
    {
        EnsureApplication();
        var window = OffscreenProofWindow(new Window { Width = 500, Height = 300 });
        try
        {
            Check("native proof placement is set before Show", HasProofWindowPlacement(window));
            window.Show(); PumpDispatcher();
            IntPtr handle = new WindowInteropHelper(window).Handle;
            Check("the actual proof HWND stays off screen", GetWindowRect(handle, out var rectangle)
                && rectangle.Right < -10000 && rectangle.Bottom < -10000);
            window.Left = -5000; window.Top = -5000; PumpDispatcher();
            Check("proof placement rejects a native window outside the isolation margin", !HasProofWindowPlacement(window));
            OffscreenProofWindow(window); PumpDispatcher();
            Check("the proof window neither activates nor enters the taskbar", HasProofWindowPlacement(window)
                && GetForegroundWindow() != handle, ProofWindowPlacementDetail(window));
        }
        finally { window.Close(); }
        Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
        return failed == 0 ? 0 : 1;
    }
}
