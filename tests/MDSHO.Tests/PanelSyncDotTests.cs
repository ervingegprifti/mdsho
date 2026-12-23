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
  /// a hollow ring in the title text's colour while sync is off, a steady dot in that colour while connected, a dot that
  /// fades away and comes back while syncing, a steady orange dot on a problem; a click opens Settings on the Sync page.
  /// </summary>
  public class PanelSyncDotTests {

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    // Clicks the dot and checks that Settings opened on the Sync page.
    private static void AssertClickOpensSyncSettings(FrameworkElement border) {
      Window shown = null;
      Func<Window, bool?> old = PanelView.ShowSettingsDialog;
      PanelView.ShowSettingsDialog = w => { shown = w; return false; };
      try {
        border.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        WpfAppHost.Pump();
      } finally {
        PanelView.ShowSettingsDialog = old;
      }
      SettingsWindow settings = Assert.IsType<SettingsWindow>(shown);
      Assert.Equal("Sync", ((ListBoxItem)((ListBox)settings.FindName("ListSettingsPages")).SelectedItem).Content);
      settings.Close();
    }

    // A panel with sync on (unless asked off) through a test folder; the round says if the folder is there.
    private static void WithPanel(Func<SyncOptions, SyncResult> round, Action<SyncService, ScreenSetupTests.FakeTimer, PanelView> body, bool on = true, FakeClock clock = null) {
      using (TempDb db = new TempDb())
      using (FakeAppServices services = new FakeAppServices()) {
        string folder = System.IO.Path.Combine(db.Folder, "Sync");
        Directory.CreateDirectory(folder);
        SyncSettings.Save(on, folder);
        SyncService sync = new SyncService(clock ?? new FakeClock(), "2.0.0", new ScreenSetupTests.FakeTimer(), a => a(), null, null, null, null, round);
        ScreenSetupTests.FakeTimer dotTimer = new ScreenSetupTests.FakeTimer();
        services.Services.Sync = sync;
        services.Services.SyncIndicator = new SyncIndicator(sync, dotTimer, a => a());
        WpfAppHost.Run(() => {
          PanelViewModel w = new AppViewModel().AddPanel("TEST", 100, 100);
          PanelView view = new PanelView(w) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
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
    public void The_connected_dot_stays_visible_and_its_click_opens_the_Sync_page() {
      WithPanel(o => new SyncResult { FolderReachable = true }, (sync, timer, view) => {
        sync.SyncNow();
        WpfAppHost.Pump();
        FrameworkElement border = Named<FrameworkElement>(view, "BorderSyncDot");
        Ellipse dot = Named<Ellipse>(view, "EllipseSyncDot");
        Control title = Named<Control>(view, "EditableTextBlockHeaderTitle");
        // A steady filled dot in the title's colour, with no ring.
        Assert.True(border.IsVisible);
        Assert.False(dot.HasAnimatedProperties);
        Assert.Equal(1, dot.Opacity);
        Assert.Equal(((SolidColorBrush)title.Foreground).Color, ((SolidColorBrush)dot.Fill).Color);
        Assert.Null(dot.Stroke);
        TextBlock tip = Assert.IsType<TextBlock>(border.ToolTip);
        Assert.StartsWith("Shortcuts synced", tip.Text);
        Assert.EndsWith(" Click for Sync settings.", tip.Text);
        Assert.Equal(Cursors.Hand, border.Cursor);
        AssertClickOpensSyncSettings(border);
      });
    }

    [Fact]
    public void The_tooltip_is_built_when_it_opens() {
      FakeClock clock = new FakeClock();
      WithPanel(o => new SyncResult { FolderReachable = true }, (sync, timer, view) => {
        SyncSettings.LastTime = clock.Now;
        sync.SyncNow();
        WpfAppHost.Pump();
        FrameworkElement border = Named<FrameworkElement>(view, "BorderSyncDot");
        clock.Now = clock.Now.AddMinutes(5);
        border.RaiseEvent((ToolTipEventArgs)Activator.CreateInstance(typeof(ToolTipEventArgs),
          System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new object[] { true }, null));
        Assert.Equal("Shortcuts synced 5 minutes ago. Click for Sync settings.", Assert.IsType<TextBlock>(border.ToolTip).Text);
      }, clock: clock);
    }

    [Fact]
    public void Sync_off_shows_a_hollow_1px_ring_in_the_title_text_colour_and_its_click_opens_the_Sync_page() {
      WithPanel(o => new SyncResult { FolderReachable = true }, (sync, timer, view) => {
        FrameworkElement border = Named<FrameworkElement>(view, "BorderSyncDot");
        Ellipse dot = Named<Ellipse>(view, "EllipseSyncDot");
        Control title = Named<Control>(view, "EditableTextBlockHeaderTitle");
        // A 1 px ring in the title's colour, with nothing inside.
        Assert.True(border.IsVisible);
        Assert.False(dot.HasAnimatedProperties);
        Assert.Equal(1, dot.Opacity);
        Assert.Equal(1, dot.StrokeThickness);
        Assert.Equal(((SolidColorBrush)title.Foreground).Color, ((SolidColorBrush)dot.Stroke).Color);
        Assert.Equal(0, ((SolidColorBrush)dot.Fill).Color.A);
        Assert.Equal("Sync is off. Click for Sync settings.", Assert.IsType<TextBlock>(border.ToolTip).Text);
        Assert.Equal(Cursors.Hand, border.Cursor);
        AssertClickOpensSyncSettings(border);
      }, on: false);
    }

    [Fact]
    public void A_long_round_shows_a_fading_dot_in_the_title_text_colour_a_little_right_of_the_title_text() {
      bool visible = false, fading = false, scaled = true;
      Rect dotPlace = Rect.Empty, borderPlace = Rect.Empty, dock = Rect.Empty;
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
            // Just the dot fading: its opacity is animated, nothing scales it.
            fading = DependencyPropertyHelper.GetValueSource(dot, UIElement.OpacityProperty).IsAnimated;
            scaled = dot.RenderTransform is ScaleTransform;
            FrameworkElement header = Named<FrameworkElement>(view, "GridHeader");
            dotPlace = dot.TransformToAncestor(header).TransformBounds(new Rect(dot.RenderSize));
            borderPlace = border.TransformToAncestor(header).TransformBounds(new Rect(border.RenderSize));
            Control title = Named<Control>(view, "EditableTextBlockHeaderTitle");
            TextBlock text = Assert.IsType<TextBlock>(title.Template.FindName("PART_Display", title));
            textRight = text.TransformToAncestor(header).Transform(new Point(0, 0)).X + text.DesiredSize.Width;
            FrameworkElement d = Named<FrameworkElement>(view, "ButtonHeaderDockLeft");
            dock = d.TransformToAncestor(header).TransformBounds(new Rect(d.RenderSize));
            Assert.Equal(((SolidColorBrush)title.Foreground).Color, ((SolidColorBrush)dot.Fill).Color);
          }
        };
        sync.SyncNow();
        WpfAppHost.Pump();
        Assert.True(visible);
        Assert.True(fading);
        Assert.False(scaled);
        // 12 px after the text, about 6 px of room after the dot, well left of the dock buttons.
        Assert.InRange(dotPlace.Left - textRight, 11.5, 12.5);
        Assert.InRange(borderPlace.Right - dotPlace.Right, 5.5, 6.5);
        Assert.True(borderPlace.Right < dock.Left - 20);
        // Done: the steady connected dot is back, no animation left, at full opacity for next time.
        Assert.True(Named<FrameworkElement>(view, "BorderSyncDot").IsVisible);
        Ellipse after = Named<Ellipse>(view, "EllipseSyncDot");
        Assert.False(after.HasAnimatedProperties);
        Assert.Equal(1, after.Opacity);
      });
    }

    [Fact]
    public void The_fading_dot_follows_the_panel_title_text_colour() {
      Color dotColour = Colors.Transparent;
      WithPanel(o => new SyncResult { FolderReachable = true }, (sync, timer, view) => {
        // A title colour of the panel's own: the dot must take it, not the theme's default.
        PanelViewModel panel = Assert.IsType<PanelViewModel>(view.DataContext);
        panel.Appearance.TitleTextColor = "#FF12AB34";
        WpfAppHost.Pump();
        sync.Changed += () => {
          if (sync.State == SyncState.Syncing && timer.Running) {
            timer.Fire();
            WpfAppHost.Pump();
            dotColour = ((SolidColorBrush)Named<Ellipse>(view, "EllipseSyncDot").Fill).Color;
          }
        };
        sync.SyncNow();
        WpfAppHost.Pump();
        Assert.Equal(Color.FromArgb(0xFF, 0x12, 0xAB, 0x34), dotColour);
      });
    }

    [Fact]
    public void The_fade_comes_on_at_once_then_fades_away_over_about_a_second_and_a_bit() {
      System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames fade = PanelView.SyncDotFade();
      System.Windows.Media.Animation.DoubleKeyFrame[] frames = fade.KeyFrames.Cast<System.Windows.Media.Animation.DoubleKeyFrame>().ToArray();
      Assert.Equal(System.Windows.Media.Animation.RepeatBehavior.Forever, fade.RepeatBehavior);
      Assert.InRange(fade.Duration.TimeSpan.TotalMilliseconds, 1300, 1500);
      Assert.True(fade.IsFrozen);
      // A few steps a second: at full speed it slows typing in a note while a round runs.
      Assert.Equal(5, System.Windows.Media.Animation.Timeline.GetDesiredFrameRate(fade));
      // Full at once at the start of each cycle...
      Assert.Equal(2, frames.Length);
      Assert.IsType<System.Windows.Media.Animation.DiscreteDoubleKeyFrame>(frames[0]);
      Assert.Equal(TimeSpan.Zero, frames[0].KeyTime.TimeSpan);
      Assert.Equal(1, frames[0].Value);
      // ...then a smooth fade to almost nothing over about 1.2 s, which stays until the next cycle.
      Assert.IsNotType<System.Windows.Media.Animation.DiscreteDoubleKeyFrame>(frames[1]);
      Assert.InRange(frames[1].KeyTime.TimeSpan.TotalMilliseconds, 1100, 1300);
      Assert.InRange(frames[1].Value, 0, 0.1);
      Assert.True(frames[1].KeyTime.TimeSpan < fade.Duration.TimeSpan, "a short rest before it comes on again");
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
        AssertClickOpensSyncSettings(border);
      });
    }
  }
}
