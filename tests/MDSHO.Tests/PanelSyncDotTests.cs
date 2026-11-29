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
  /// 2.1.0: each panel's title bar shows the sync dot just right of the title text. It follows <see cref="SyncIndicator"/>:
  /// a blue heartbeat while syncing, a steady orange dot on a problem; a click opens Settings on the Sync page.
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
    public void A_long_round_shows_a_beating_blue_dot_just_right_of_the_title_text() {
      bool visible = false, beating = false;
      Point origin = new Point();
      Rect dotPlace = Rect.Empty, dock = Rect.Empty;
      double textRight = double.NaN;
      WithPanel(o => new SyncResult { FolderReachable = true }, (sync, timer, view) => {
        // Start a round, then let the second pass while it runs.
        sync.Changed += () => {
          if (sync.State == SyncState.Syncing && timer.Running) {
            timer.Fire();
            WpfAppHost.Pump();
            FrameworkElement border = Named<FrameworkElement>(view, "BorderSyncDot");
            Ellipse dot = Named<Ellipse>(view, "EllipseSyncDot");
            visible = border.IsVisible;
            beating = dot.RenderTransform is ScaleTransform scale && scale.HasAnimatedProperties;
            origin = dot.RenderTransformOrigin;
            FrameworkElement header = Named<FrameworkElement>(view, "GridHeader");
            dotPlace = border.TransformToAncestor(header).TransformBounds(new Rect(border.RenderSize));
            Control title = Named<Control>(view, "EditableTextBlockHeaderTitle");
            TextBlock text = Assert.IsType<TextBlock>(title.Template.FindName("PART_Display", title));
            textRight = text.TransformToAncestor(header).Transform(new Point(0, 0)).X + text.DesiredSize.Width;
            FrameworkElement d = Named<FrameworkElement>(view, "ButtonHeaderDockWindowLeft");
            dock = d.TransformToAncestor(header).TransformBounds(new Rect(d.RenderSize));
            Assert.Equal(((SolidColorBrush)view.FindResource("Theme.SyncDot")).Color, ((SolidColorBrush)dot.Fill).Color);
          }
        };
        sync.SyncNow();
        WpfAppHost.Pump();
        Assert.True(visible);
        Assert.True(beating);
        Assert.Equal(new Point(0.5, 0.5), origin);
        // Right after the text, well left of the dock buttons.
        Assert.InRange(dotPlace.Left, textRight - 0.5, textRight + 4);
        Assert.True(dotPlace.Right < dock.Left - 20);
        // Done: gone, and no animation left.
        Assert.False(Named<FrameworkElement>(view, "BorderSyncDot").IsVisible);
        Ellipse after = Named<Ellipse>(view, "EllipseSyncDot");
        Assert.False(after.RenderTransform is ScaleTransform s && s.HasAnimatedProperties);
        Assert.False(after.HasAnimatedProperties);
      });
    }

    [Fact]
    public void The_heartbeat_is_a_strong_beat_a_smaller_beat_then_a_rest_about_once_a_second() {
      System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames beat = DesktopWindowView.SyncDotHeartbeat();
      double[] values = beat.KeyFrames.Cast<System.Windows.Media.Animation.DoubleKeyFrame>().Select(k => k.Value).ToArray();
      TimeSpan[] times = beat.KeyFrames.Cast<System.Windows.Media.Animation.DoubleKeyFrame>().Select(k => k.KeyTime.TimeSpan).ToArray();
      Assert.Equal(System.Windows.Media.Animation.RepeatBehavior.Forever, beat.RepeatBehavior);
      Assert.InRange(beat.Duration.TimeSpan.TotalMilliseconds, 1000, 1200);
      // Peaks: the first about 1.6, the second about 1.3, back to 1 in between and at the end.
      Assert.Equal(1.6, values.Max(), 1);
      int first = Array.IndexOf(values, values.Max());
      Assert.InRange(times[first].TotalMilliseconds, 80, 160);
      double second = values.Skip(first + 1).SkipWhile(v => v > 1.05).Max();
      Assert.Equal(1.3, second, 1);
      Assert.Equal(1, values.Last());
      Assert.True(times.Last().TotalMilliseconds <= 600, "a rest after the two beats");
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
        Assert.False(dot.RenderTransform is ScaleTransform scale && scale.HasAnimatedProperties);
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
