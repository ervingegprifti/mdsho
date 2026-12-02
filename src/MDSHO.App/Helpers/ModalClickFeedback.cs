using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MDSHO.Helpers {

  /// <summary>
  /// Shows a WPF modal dialog with a visible answer when the user clicks a disabled MDSHO window behind it: the dialog
  /// shakes, instead of only making Windows' "not allowed" sound. Windows sends WM_SETCURSOR with an HTERROR hit test and
  /// a button-down message to the disabled window; a thread CALLWNDPROC hook sees that while a dialog is open, so no
  /// global mouse hook is needed. Note windows are not modals and do not go through here.
  /// </summary>
  public static class ModalClickFeedback {

    private const int WH_CALLWNDPROC = 4;
    private const int WM_SETCURSOR = 0x20;
    private const short HTERROR = -2;
    private const int WM_LBUTTONDOWN = 0x201;
    private const int WM_RBUTTONDOWN = 0x204;
    private const int WM_MBUTTONDOWN = 0x207;
    private const int WM_XBUTTONDOWN = 0x20B;

    [StructLayout(LayoutKind.Sequential)]
    private struct CWPSTRUCT {
      public IntPtr LParam;
      public IntPtr WParam;
      public int Message;
      public IntPtr Hwnd;
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    private static readonly object gate = new object();
    private static readonly List<Window> open = new List<Window>();
    private static readonly HashSet<Window> shaking = new HashSet<Window>();
    private static readonly HookProc hookProc = OnSentMessage;
    private static IntPtr hook;

    /// <summary>The topmost open modal dialog, else null.</summary>
    public static Window OpenDialog {
      get { lock (gate) { return open.Count == 0 ? null : open[open.Count - 1]; } }
    }

    /// <summary>True while the blocked-click hook is installed. Tests check it.</summary>
    public static bool IsListening {
      get { lock (gate) { return hook != IntPtr.Zero; } }
    }

    /// <summary>The feedback to give. Tests replace it so they don't animate a window.</summary>
    public static Action<Window> Shake = ShakeWindow;

    /// <summary>Shows a dialog; tests replace it so no modal window blocks them.</summary>
    public static Func<Window, bool?> ShowDialogCore = window => window.ShowDialog();

    /// <summary>Shows <paramref name="dialog"/> modally, with a shake when the user clicks a disabled window behind it.</summary>
    public static bool? ShowDialog(Window dialog) {
      Begin(dialog);
      try {
        return ShowDialogCore(dialog);
      } finally {
        End(dialog);
      }
    }

    private static void Begin(Window dialog) {
      lock (gate) {
        if (open.Count == 0 && hook == IntPtr.Zero) {
          hook = SetWindowsHookEx(WH_CALLWNDPROC, hookProc, IntPtr.Zero, GetCurrentThreadId());
        }
        open.Add(dialog);
      }
    }

    private static void End(Window dialog) {
      lock (gate) {
        open.Remove(dialog);
        if (open.Count == 0 && hook != IntPtr.Zero) {
          UnhookWindowsHookEx(hook);
          hook = IntPtr.Zero;
        }
      }
    }

    private static IntPtr OnSentMessage(int code, IntPtr wParam, IntPtr lParam) {
      if (code >= 0) {
        try {
          CWPSTRUCT sent = Marshal.PtrToStructure<CWPSTRUCT>(lParam);
          Report(sent.Message, sent.LParam);
        } catch (Exception ex) {
          MDSHO.Common.AppLog.Warning(ex, "Modal click feedback could not read a sent message");
        }
      }
      return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    /// <summary>
    /// Handles a sent message. Tests call this with the WM_SETCURSOR signal Windows sends for a click on a disabled
    /// window, without having to synthesise a real mouse click.
    /// </summary>
    public static void Report(int message, IntPtr lParam) {
      if (!IsBlockedClick(message, lParam)) {
        return;
      }
      Window dialog = OpenDialog;
      if (dialog == null) {
        return;
      }
      Action<Window> shake = Shake;
      if (dialog.Dispatcher.CheckAccess()) {
        shake(dialog);
      } else {
        dialog.Dispatcher.BeginInvoke(new Action(() => shake(dialog)));
      }
    }

    /// <summary>True for WM_SETCURSOR with HTERROR and a mouse button going down (the blocked-click signal).</summary>
    public static bool IsBlockedClick(int message, IntPtr lParam) {
      if (message != WM_SETCURSOR) {
        return false;
      }
      long p = lParam.ToInt64();
      if ((short)(p & 0xFFFF) != HTERROR) {
        return false;
      }
      int mouse = (int)((p >> 16) & 0xFFFF);
      return mouse == WM_LBUTTONDOWN || mouse == WM_RBUTTONDOWN || mouse == WM_MBUTTONDOWN || mouse == WM_XBUTTONDOWN;
    }

    /// <summary>True while the window shakes.</summary>
    public static bool IsShaking(Window window) {
      lock (gate) { return shaking.Contains(window); }
    }

    /// <summary>Shakes the dialog briefly, ending exactly where it started. Does nothing while it shakes already.</summary>
    public static void ShakeWindow(Window window) {
      if (window == null || !window.IsVisible || window.WindowState != WindowState.Normal ||
          !(window.GetAnimationBaseValue(Window.LeftProperty) is double left) || double.IsNaN(left)) {
        return;
      }
      double[] offsets = { -8, 7, -6, 5, -3, 2, 0 };
      DoubleAnimationUsingKeyFrames shake = new DoubleAnimationUsingKeyFrames {
        Duration = TimeSpan.FromMilliseconds(45 * offsets.Length),
        FillBehavior = FillBehavior.Stop
      };
      for (int i = 0; i < offsets.Length; i++) {
        shake.KeyFrames.Add(new LinearDoubleKeyFrame(left + offsets[i], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(45 * (i + 1)))));
      }
      lock (gate) {
        if (!shaking.Add(window)) {
          return;
        }
      }
      void Forget(object sender, EventArgs e) {
        window.Closed -= Forget;
        lock (gate) { shaking.Remove(window); }
      }
      window.Closed += Forget;
      shake.Completed += (s, e) => {
        // The moves wrote the last animated position into Left itself, so it goes back by hand.
        window.BeginAnimation(Window.LeftProperty, null);
        if (window.IsVisible) {
          window.Left = left;
        }
        Forget(s, e);
      };
      window.BeginAnimation(Window.LeftProperty, shake);
    }
  }
}
