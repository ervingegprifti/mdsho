using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Clicking a disabled window while a modal dialog is open makes Windows beep; the dialog now shakes so it is clear
  /// which window has to be closed. The signal is WM_SETCURSOR with HTERROR and a mouse button going down.
  /// </summary>
  public class ModalClickFeedbackTests {

    private const int WM_SETCURSOR = 0x20;
    private const int WM_LBUTTONDOWN = 0x201;
    private const int WM_MOUSEMOVE = 0x200;
    private const int HTERROR = -2;
    private const int HTCLIENT = 1;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    private static IntPtr Signal(int hitTest, int mouseMessage) {
      long p = (hitTest & 0xFFFFL) | ((long)mouseMessage << 16);
      return new IntPtr(p);
    }

    [Fact]
    public void Only_a_button_down_on_a_disabled_window_is_a_blocked_click() {
      Assert.True(ModalClickFeedback.IsBlockedClick(WM_SETCURSOR, Signal(HTERROR, WM_LBUTTONDOWN)));
      Assert.False(ModalClickFeedback.IsBlockedClick(WM_SETCURSOR, Signal(HTERROR, WM_MOUSEMOVE)));
      Assert.False(ModalClickFeedback.IsBlockedClick(WM_SETCURSOR, Signal(HTCLIENT, WM_LBUTTONDOWN)));
      Assert.False(ModalClickFeedback.IsBlockedClick(WM_LBUTTONDOWN, Signal(HTERROR, WM_LBUTTONDOWN)));
    }

    [Fact]
    public void The_hook_and_the_open_dialog_last_exactly_as_long_as_the_modal_show() {
      WpfAppHost.Run(() => {
        Func<Window, bool?> oldShow = ModalClickFeedback.ShowDialogCore;
        Window dialog = new Window();
        bool listeningInside = false;
        Window openInside = null;
        try {
          ModalClickFeedback.ShowDialogCore = w => {
            listeningInside = ModalClickFeedback.IsListening;
            openInside = ModalClickFeedback.OpenDialog;
            return false;
          };
          ModalClickFeedback.ShowDialog(dialog);
        } finally {
          ModalClickFeedback.ShowDialogCore = oldShow;
          dialog.Close();
        }
        Assert.True(listeningInside);
        Assert.Same(dialog, openInside);
        Assert.False(ModalClickFeedback.IsListening);
        Assert.Null(ModalClickFeedback.OpenDialog);
      });
    }

    [Fact]
    public void The_blocked_click_signal_shakes_only_the_open_dialog() {
      WpfAppHost.Run(() => {
        Func<Window, bool?> oldShow = ModalClickFeedback.ShowDialogCore;
        Action<Window> oldShake = ModalClickFeedback.Shake;
        Window dialog = new Window();
        List<Window> shaken = new List<Window>();
        try {
          ModalClickFeedback.ShowDialogCore = w => {
            ModalClickFeedback.Report(WM_SETCURSOR, Signal(HTERROR, WM_MOUSEMOVE));
            Assert.Empty(shaken);
            ModalClickFeedback.Report(WM_SETCURSOR, Signal(HTERROR, WM_LBUTTONDOWN));
            return false;
          };
          ModalClickFeedback.Shake = shaken.Add;
          ModalClickFeedback.ShowDialog(dialog);
        } finally {
          ModalClickFeedback.ShowDialogCore = oldShow;
          ModalClickFeedback.Shake = oldShake;
          dialog.Close();
        }
        Assert.Equal(new[] { dialog }, shaken);
        ModalClickFeedback.Report(WM_SETCURSOR, Signal(HTERROR, WM_LBUTTONDOWN));
        Assert.Single(shaken);
      });
    }

    [Fact]
    public void A_blocked_click_on_a_panel_shakes_the_real_Settings_window() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          AppViewModel app = new AppViewModel();
          PanelViewModel panel = app.AddPanel("PANEL", 100, 100);
          PanelView view = new PanelView(panel) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
          view.Show();
          WpfAppHost.Pump();
          IntPtr panelHandle = new WindowInteropHelper(view).Handle;

          Window settings = null;
          List<Window> shaken = new List<Window>();
          Func<Window, bool?> oldShow = PanelView.ShowSettingsDialog;
          Action<Window> oldShake = ModalClickFeedback.Shake;
          bool clicked = false;
          try {
            PanelView.ShowSettingsDialog = w => { settings = w; return ModalClickFeedback.ShowDialog(w); };
            ModalClickFeedback.Shake = shaken.Add;
            // The sync callback runs on the dispatcher while ShowDialog owns the message loop.
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => {
              SendMessage(panelHandle, WM_SETCURSOR, panelHandle, Signal(HTERROR, WM_LBUTTONDOWN));
              clicked = true;
              settings.Close();
            }));
            view.ShowSettingsWindow();
          } finally {
            PanelView.ShowSettingsDialog = oldShow;
            ModalClickFeedback.Shake = oldShake;
            if (view.IsVisible) { view.Close(); }
            WpfAppHost.Pump();
          }
          Assert.True(clicked);
          Assert.True(shaken.Contains(settings), "The blocked click did not shake Settings.");
        });
      }
    }
  }
}
