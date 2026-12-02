using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A sync from another PC can close a panel while its modal Settings or Colours window is open. Windows destroys a
  /// window's owned windows before the owner itself, which hides the dialog without ending its ShowDialog loop: every
  /// other panel stays disabled and MDSHO looks hung. The dialog must close through WPF before its owner goes away.
  /// </summary>
  public class PanelDialogOwnerCloseTests {

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hWnd);

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    // A regression must fail the test, not hang it: release the modal frame if the dialog was destroyed with its owner.
    private static void ReleaseIfStuck(Window dialog) {
      FieldInfo frame = typeof(Window).GetField("_dispatcherFrame", BindingFlags.Instance | BindingFlags.NonPublic);
      if (frame?.GetValue(dialog) is DispatcherFrame dispatcherFrame) {
        dispatcherFrame.Continue = false;
      }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_panel_removed_by_sync_closes_its_modal_dialog_and_restores_the_other_panel(bool settings) {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          AppViewModel app = new AppViewModel();
          PanelViewModel removed = app.AddPanel("Removed", 400, 100);
          PanelView view = new PanelView(removed) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
          PanelView other = new PanelView(app.AddPanel("Kept", 100, 100)) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
          other.Show();
          view.Show();
          WpfAppHost.Pump();
          IntPtr otherHandle = new WindowInteropHelper(other).Handle;

          Window dialog = null;
          bool returned = false;
          bool stuck = false;
          bool otherEnabled = false;
          DispatcherTimer watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
          watchdog.Tick += (s, e) => {
            if (!returned && dialog != null) {
              stuck = true;
              ReleaseIfStuck(dialog);
            }
          };
          SyncResult sync = new SyncResult { FolderReachable = true, Applied = true };
          sync.RemovedPanels.Add(removed.ID);
          Func<Window, bool?> old = PanelView.ShowSettingsDialog;
          PanelView.ShowSettingsDialog = w => { dialog = w; return w.ShowDialog(); };
          try {
            // App.ShowSyncedChanges runs from a callback on the UI dispatcher, inside the modal loop.
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => {
              DataStore.Panels.Delete(removed.ID);
              app.ApplySync(sync, w => { }, w => w.CloseThisWindow(null));
            }));
            watchdog.Start();
            if (settings) {
              view.ShowSettingsWindow();
            } else {
              MenuItem colours = Named<MenuItem>(view, "MenuItemHeaderChangeColours");
              colours.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, colours));
            }
            returned = true;
            otherEnabled = IsWindowEnabled(otherHandle);
          } finally {
            watchdog.Stop();
            PanelView.ShowSettingsDialog = old;
            if (dialog != null && dialog.IsVisible) { dialog.Close(); }
            if (view.IsVisible) { view.Close(); }
            if (other.IsVisible) { other.Close(); }
            WpfAppHost.Pump();
          }

          Assert.True(returned, "The modal dialog never let ShowDialog return.");
          Assert.False(stuck, "The dialog was destroyed with its owner panel, leaving the app in the modal loop.");
          Assert.False(view.IsVisible);
          Assert.DoesNotContain(removed, app.Panels);
          Assert.Null(PanelView.OpenSettings);
          Assert.True(otherEnabled, "The other panel stayed disabled after the dialog closed.");
        });
      }
    }
  }
}
