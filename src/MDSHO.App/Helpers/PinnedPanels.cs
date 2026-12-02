using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using MDSHO.Infrastructure;

namespace MDSHO.Helpers {

  /// <summary>
  /// Note windows and pinned panels (Keep on top). MDSHO's dialogs are always on top, so only a note, which is a normal
  /// window, could open behind a pinned panel.
  /// </summary>
  public static class PinnedPanels {

    /// <summary>Whether a window is the active one. Tests replace it, since off-screen test windows are never activated.</summary>
    public static Func<Window, bool> IsActiveWindow = window => window.IsActive;

    /// <summary>
    /// Shows a note the user just opened above the pinned panels, until the user leaves it. The note's own pin is not
    /// changed.
    /// </summary>
    public static void ShowAbove(Window note) {
      IntPtr handle = new WindowInteropHelper(note).Handle;
      if (note.Topmost || !IsActiveWindow(note) || WindowZOrder.IsTopmost(handle) || !AnyPinned()) {
        return;
      }
      WindowZOrder.SetTopmost(handle, true);
      EventHandler left = null;
      left = (s, e) => {
        note.Deactivated -= left;
        // Later, when Windows has put the window the user went to in front.
        note.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => Left(note)));
      };
      note.Deactivated += left;
    }

    /// <summary>The user left the note: back among the normal windows, behind the one in front (unless the note is pinned).</summary>
    public static void Left(Window note) {
      IntPtr handle = new WindowInteropHelper(note).Handle;
      if (handle == IntPtr.Zero || note.Topmost || !WindowZOrder.IsTopmost(handle)) {
        return;
      }
      WindowZOrder.SetTopmost(handle, false);
      IntPtr front = WindowZOrder.Foreground();
      if (front != handle && WindowZOrder.IsAlive(front) && !WindowZOrder.IsTopmost(front)) {
        WindowZOrder.PlaceBehind(handle, front);
      }
    }

    /// <summary>
    /// The notes the panel owns get no owner: Windows moves owned windows on and off the top with their owner, and a new
    /// note has its panel as the owner.
    /// </summary>
    public static void ReleaseNotes(Window panel) {
      foreach (TextEditWindow note in panel.OwnedWindows.OfType<TextEditWindow>().Where(TextEditWindow.OpenNoteWindows.Contains).ToList()) {
        note.Owner = null;
      }
    }

    private static bool AnyPinned() {
      return Application.Current?.Windows.OfType<PanelView>().Any(v => v.Topmost && v.IsVisible) == true;
    }
  }
}
