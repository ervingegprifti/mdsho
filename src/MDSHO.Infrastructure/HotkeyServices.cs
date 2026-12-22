using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using MDSHO.Common;

// EnumWindows: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumwindows
// QueryFullProcessImageName: https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-queryfullprocessimagenamew
// DWMWA_CLOAKED: https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute
// GetAsyncKeyState: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getasynckeystate

namespace MDSHO.Infrastructure {

  /// <summary>The visible top-level windows of running apps, front to back, and bringing one to the front.</summary>
  public sealed class AppWindows : IAppWindows {
    private const uint GW_OWNER = 4;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const int DWMWA_CLOAKED = 14;
    private const int SW_RESTORE = 9;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int size);

    /// <summary>Every window a person can switch to, front to back, with its title and its program's path.</summary>
    public IReadOnlyList<AppWindow> All() {
      List<AppWindow> found = new List<AppWindow>();
      Dictionary<uint, string> paths = new Dictionary<uint, string>();
      uint own = (uint)Environment.ProcessId;
      EnumWindows((hwnd, _) => {
        try {
          if (!IsSwitchable(hwnd)) {
            return true;
          }
          GetWindowThreadProcessId(hwnd, out uint processId);
          if (processId == 0 || processId == own) {
            return true;
          }
          if (!paths.TryGetValue(processId, out string path)) {
            path = PathOf(processId);
            paths[processId] = path;
          }
          if (path.Length > 0) {
            found.Add(new AppWindow(hwnd, TitleOf(hwnd), path));
          }
        } catch (Exception ex) {
          AppLog.Warning(null, "A window could not be read: {ErrorType}", ex.GetType().FullName);
        }
        return true;
      }, IntPtr.Zero);
      return found;
    }

    /// <summary>The windows of the app with this program name, front to back (the first is the most recently used).</summary>
    public IReadOnlyList<AppWindow> WindowsOf(string exeName) {
      List<AppWindow> found = new List<AppWindow>();
      foreach (AppWindow window in All()) {
        if (AppNames.Same(exeName, window.ExePath)) {
          found.Add(window);
        }
      }
      return found;
    }

    // Visible, not owned by another window, not a tool window, not hidden by the shell (cloaked), with a title.
    private static bool IsSwitchable(IntPtr hwnd) {
      if (!IsWindowVisible(hwnd) || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero) {
        return false;
      }
      if ((GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64() & WS_EX_TOOLWINDOW) != 0) {
        return false;
      }
      if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) {
        return false;
      }
      return GetWindowTextLength(hwnd) > 0;
    }

    private static string TitleOf(IntPtr hwnd) {
      int length = GetWindowTextLength(hwnd);
      StringBuilder text = new StringBuilder(length + 1);
      GetWindowText(hwnd, text, text.Capacity);
      return text.ToString();
    }

    // The full path of the process's program; empty when it can't be read (an elevated process may still be read).
    private static string PathOf(uint processId) {
      IntPtr process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
      if (process == IntPtr.Zero) {
        return "";
      }
      try {
        StringBuilder path = new StringBuilder(1024);
        int size = path.Capacity;
        return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString(0, size) : "";
      } finally {
        CloseHandle(process);
      }
    }

    /// <summary>True when the window is minimised.</summary>
    public bool IsMinimized(IntPtr window) => IsIconic(window);

    /// <summary>Restores a minimised window.</summary>
    public void Restore(IntPtr window) => ShowWindow(window, SW_RESTORE);

    /// <summary>Asks Windows to put the window in front (it may refuse; check <see cref="Foreground"/>).</summary>
    public void BringToFront(IntPtr window) => SetForegroundWindow(window);

    /// <summary>The window in front now.</summary>
    public IntPtr Foreground => GetForegroundWindow();
  }

  /// <summary>Whether a mouse button or a keyboard key is held down now (GetAsyncKeyState).</summary>
  public sealed class KeyboardState : IKeyboardState {
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    /// <summary>
    /// The virtual keys watched: the mouse buttons (1, 2, 4, 5, 6; a double click's second press is still down when it
    /// fires) and every keyboard key. 3 is Ctrl+Break, also a key.
    /// </summary>
    public static IReadOnlyList<int> WatchedKeys { get; } = Enumerable.Range(0x01, 0xFE).ToArray();

    /// <summary>True while a mouse button or any keyboard key is down.</summary>
    public bool AnyKeyDown() {
      foreach (int key in WatchedKeys) {
        if ((GetAsyncKeyState(key) & 0x8000) != 0) {
          return true;
        }
      }
      return false;
    }
  }

  /// <summary>Starts an app's program through the shell, in the program's folder.</summary>
  public sealed class AppStarter : IAppStarter {
    /// <summary>False when the file is gone or Windows can't start it.</summary>
    public bool Start(string exePath) {
      try {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) {
          return false;
        }
        Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exePath) ?? "" })?.Dispose();
        return true;
      } catch (Exception ex) {
        AppLog.Warning(ex, "A hotkey could not start its app");
        return false;
      }
    }
  }
}
