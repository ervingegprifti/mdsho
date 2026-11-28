using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.1.0: each panel's title bar shows the sync dot at the right of the title, before the dock buttons. It follows
  /// <see cref="SyncIndicator"/>; a click opens Settings on the Sync page.
  /// </summary>
  public class PanelSyncDotTests {

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    // A panel with sync on through a test folder; the round says if the folder is there.
    private static void WithPanel(Func<SyncOptions, SyncResult> round, Action<SyncService, ScreenSetupTests.FakeTimer, DesktopWindowView> body) {
      using (TempDb db = new TempDb())
      using (FakeAppServices services = new FakeAppServices()) {
        string folder = System.IO.Path.Combine(db.Folder, "Sync");
        Directory.CreateDirectory(folder);
        SyncSettings.Save(true, folder);
        SyncService sync = new SyncService(new FakeClock(), "2.0.0", new ScreenSetupTests.FakeTimer(), a => a(), null, null, null, null, round);
        ScreenSetupTests.FakeTimer dotTimer = new ScreenSetupTests.FakeTimer();
        services.Services.Sync = sync;
        services.Services.SyncIndicator = new SyncIndicator(sync, dotTimer, a => a());
        WpfAppHost.Run(() => {
          DesktopWindowViewModel w = new AppViewModel().AddWindow("TEST", 100, 100);
          DesktopWindowView view = new DesktopWindowView(w) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
          view.Show();
          try {
            WpfAppHost.Pump();
            body(sync, dotTimer, view);
          } finally {
            view.Close();
          }
        });
      }
    }

    [Fact]
    public void No_dot_when_all_is_well() {
      WithPanel(o => new SyncResult { FolderReachable = true }, (sync, timer, view) => {
        sync.SyncNow();
        WpfAppHost.Pump();
        Assert.False(Named<FrameworkElement>(view, "BorderSyncDot").IsVisible);
      });
    }

    [Fact]
    public void A_long_round_shows_a_fading_blue_dot_right_of_the_title() {
      bool visible = false, fading = false;
      Rect dotPlace = Rect.Empty, title = Rect.Empty, dock = Rect.Empty;
      WithPanel(o => new SyncResult { FolderReachable = true }, (sync, timer, view) => {
        // Start a round, then let the second pass while it runs.
        sync.Changed += () => {
          if (sync.State == SyncState.Syncing && timer.Running) {
            timer.Fire();
            WpfAppHost.Pump();
            FrameworkElement border = Named<FrameworkElement>(view, "BorderSyncDot");
            Ellipse dot = Named<Ellipse>(view, "EllipseSyncDot");
            visible = border.IsVisible;
            fading = dot.HasAnimatedProperties;
            FrameworkElement header = (FrameworkElement)border.Parent;
            dotPlace = border.TransformToAncestor(header).TransformBounds(new Rect(border.RenderSize));
            FrameworkElement t = Named<FrameworkElement>(view, "EditableTextBlockHeaderTitle");
            title = t.TransformToAncestor(header).TransformBounds(new Rect(t.RenderSize));
            FrameworkElement d = Named<FrameworkElement>(view, "ButtonHeaderDockWindowLeft");
            dock = d.TransformToAncestor(header).TransformBounds(new Rect(d.RenderSize));
            Assert.Equal(((SolidColorBrush)view.FindResource("Theme.SyncDot")).Color, ((SolidColorBrush)dot.Fill).Color);
          }
        };
        sync.SyncNow();
        WpfAppHost.Pump();
        Assert.True(visible);
        Assert.True(fading);
        Assert.True(dotPlace.Right <= dock.Left + 0.5 && dotPlace.Left >= title.Left);
        // Done: gone.
        Assert.False(Named<FrameworkElement>(view, "BorderSyncDot").IsVisible);
      });
    }

    [Fact]
    public void A_problem_shows_a_steady_orange_dot_whose_click_opens_the_Sync_page() {
      WithPanel(o => new SyncResult { FolderReachable = false }, (sync, timer, view) => {
        sync.SyncNow();
        WpfAppHost.Pump();
        FrameworkElement border = Named<FrameworkElement>(view, "BorderSyncDot");
        Ellipse dot = Named<Ellipse>(view, "EllipseSyncDot");
        Assert.True(border.IsVisible);
        Assert.False(dot.HasAnimatedProperties);
        Assert.Equal(1, dot.Opacity);
        Assert.Equal(((SolidColorBrush)view.FindResource("Theme.SyncProblemDot")).Color, ((SolidColorBrush)dot.Fill).Color);
        Assert.StartsWith("Can't sync.", Assert.IsType<TextBlock>(border.ToolTip).Text);
        Assert.Equal(Cursors.Hand, border.Cursor);
        Window shown = null;
        Func<Window, bool?> old = DesktopWindowView.ShowSettingsDialog;
        DesktopWindowView.ShowSettingsDialog = w => { shown = w; return false; };
        try {
          border.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
          WpfAppHost.Pump();
        } finally {
          DesktopWindowView.ShowSettingsDialog = old;
        }
        SettingsWindow settings = Assert.IsType<SettingsWindow>(shown);
        Assert.Equal("Sync", ((ListBoxItem)((ListBox)settings.FindName("ListSettingsPages")).SelectedItem).Content);
        settings.Close();
      });
    }
  }
}
