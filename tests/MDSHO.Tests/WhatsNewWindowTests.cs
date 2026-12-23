using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MDSHO.Common;
using MDSHO.Controls;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>The two What's new windows: the popup after an update and the list of all updates, and their icon.</summary>
  public class WhatsNewWindowTests {
    private const string Log = "## [2.10.0]\n### Added\n- **Pins** on every panel.\n- Second.\n### Fixed\n- A fix.\n## [2.9.0]\n### Changed\n- Nine.\n";

    private static WhatsNewUpdate Update(string log = Log, string from = "2.9.0", string to = "2.10.0") {
      return new WhatsNewUpdate(from, to, Changelog.Since(Changelog.Parse(log), Version.Parse(from), Version.Parse(to)));
    }

    private static WhatsNewUpdate LongUpdate() {
      return Update("## [2.10.0]\n### Added\n" + string.Concat(Enumerable.Range(1, 60).Select(i => "- Change number " + i + " that is long enough to need a second line in the popup window.\n")));
    }

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    private static void Click(Button button) {
      button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
      WpfAppHost.Pump();
    }

    private static void Place(Window window) {
      window.WindowStartupLocation = WindowStartupLocation.Manual;
      window.Left = window.Top = -10000;
      window.ShowActivated = window.ShowInTaskbar = false;
      window.Show();
      WpfAppHost.Pump();
    }

    private static void Shown<T>(Func<T> create, Action<T> check) where T : Window {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          T window = create();
          Place(window);
          try {
            check(window);
          } finally {
            if (window.IsVisible) { window.Close(); }
            WpfAppHost.Pump();
          }
        });
      }
    }

    private static AllUpdatesWindow List(string log = Log, string current = "2.10.0") {
      return new AllUpdatesWindow(Changelog.Parse(log), Version.Parse(current));
    }

    private static string TextOf(TextBlock block) {
      return new TextRange(block.ContentStart, block.ContentEnd).Text;
    }

    /// <summary>Every text of the changes, top to bottom.</summary>
    private static string[] Texts(DependencyObject root) {
      return WpfAppHost.VisualDescendants<TextBlock>(root).Select(TextOf).ToArray();
    }

    private static void PressEsc(Window window) {
      window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
      WpfAppHost.Pump();
    }

    // ---- The popup ----

    [Fact]
    public void The_popup_says_the_version_and_lists_the_changes_by_kind() {
      Shown(() => new WhatsNewWindow(Update("## [2.10.0]\n### Added\n- **Pins** on every panel.\n### Fixed\n- A fix.\n## [2.9.0]\n### Changed\n- Nine.\n", "2.8.0")), window => {
        Assert.StartsWith("What's new", window.Title);
        Assert.Equal(440, window.Width);
        Assert.True(WindowThemes.GetIsThemed(window));
        DialogTitleBar bar = Named<DialogTitleBar>(window, "TitleBar");
        AssertAsterisk(window, new IconGlyphs(true));
        Assert.Equal(new IconGlyphs(true).Times, bar.CloseGlyph);
        TextBlock heading = Named<TextBlock>(window, "TextHeading");
        Assert.Equal("MDSHO was updated to 2.10.0", heading.Text);
        Assert.Equal((15.0, FontWeights.SemiBold), (heading.FontSize, heading.FontWeight));
        Assert.Equal("Changes since 2.8.0:", Named<TextBlock>(window, "TextSince").Text);
        Assert.Equal(new[] { "New", "Pins on every panel.", "Changed", "Nine.", "Fixed", "A fix." }, Texts(Named<FrameworkElement>(window, "Changes")));
        // Bold stays bold.
        TextBlock pins = WpfAppHost.VisualDescendants<TextBlock>(Named<FrameworkElement>(window, "Changes")).Single(t => TextOf(t).StartsWith("Pins"));
        Assert.Equal(new[] { ("Pins", true), (" on every panel.", false) }, pins.Inlines.OfType<Run>().Select(r => (r.Text, r.FontWeight == FontWeights.Bold)));
      });
    }

    [Fact]
    public void The_popup_has_All_updates_on_the_left_and_a_strong_OK_on_the_right() {
      Shown(() => new WhatsNewWindow(Update()), window => {
        Button all = Named<Button>(window, "ButtonAllUpdates");
        Button ok = Named<Button>(window, "ButtonOk");
        Assert.Equal(("All updates", "OK"), (all.Content, ok.Content));
        Assert.Same(window.FindResource("StyleLinkButton"), all.Style);
        Assert.Same(window.FindResource("StyleStrongButton"), ok.Style);
        Assert.True(ok.IsDefault);
        Grid footer = Named<Grid>(window, "FooterContent");
        Assert.Equal(new Thickness(26), footer.Margin);
        Assert.Equal(26, ok.ActualHeight, 1);
        Assert.Equal(0, all.TranslatePoint(new Point(0, 0), footer).X, 1);
        Assert.Equal(footer.ActualWidth, ok.TranslatePoint(new Point(ok.ActualWidth, 0), footer).X, 1);
      });
    }

    [Fact]
    public void The_popup_does_not_take_the_focus() {
      Shown(() => {
        WhatsNewWindow window = new WhatsNewWindow(Update());
        Assert.False(window.ShowActivated);
        return window;
      }, window => {
        Assert.False(window.IsActive);
        // OK gets the focus once the user goes to the window.
        window.Activate();
        WpfAppHost.Pump();
        if (window.IsActive) { // Windows may refuse it on a desktop in use
          Assert.True(Named<Button>(window, "ButtonOk").IsKeyboardFocused);
        }
      });
    }

    [Fact]
    public void The_popup_leaves_the_keyboard_to_the_window_being_typed_in() {
      Shown(() => new Window { Width = 200, Height = 100, Content = new TextBox() }, typing => {
        typing.Activate();
        TextBox box = (TextBox)typing.Content;
        box.Focus();
        WpfAppHost.Pump();
        bool active = typing.IsActive; // Windows may refuse it on a desktop in use
        WhatsNewWindow popup = new WhatsNewWindow(Update());
        Place(popup);
        Assert.False(popup.IsActive);
        Assert.Equal(active, typing.IsActive);
        Assert.Equal(active, box.IsKeyboardFocused);
        popup.Close();
      });
    }

    [Theory]
    [InlineData("OK")]
    [InlineData("Esc")]
    [InlineData("X")]
    public void OK_Esc_and_X_close_the_popup(string how) {
      Shown(() => new WhatsNewWindow(Update()), window => {
        if (how == "OK") { Click(Named<Button>(window, "ButtonOk")); }
        if (how == "Esc") { PressEsc(window); }
        if (how == "X") { Click(Named<Button>(Named<DialogTitleBar>(window, "TitleBar"), "ButtonClose")); }
        Assert.False(window.IsVisible);
      });
    }

    [Fact]
    public void All_updates_closes_the_popup_and_opens_the_list() {
      Action old = WhatsNewWindow.OpenAllUpdates;
      int opened = 0;
      WhatsNewWindow.OpenAllUpdates = () => opened++;
      try {
        Shown(() => new WhatsNewWindow(Update()), window => {
          Click(Named<Button>(window, "ButtonAllUpdates"));
          Assert.False(window.IsVisible);
          Assert.Equal(1, opened);
        });
      } finally {
        WhatsNewWindow.OpenAllUpdates = old;
      }
    }

    [Fact]
    public void A_short_popup_is_as_high_as_its_text_and_a_long_one_scrolls() {
      double shortHeight = 0;
      Shown(() => new WhatsNewWindow(Update()), window => {
        shortHeight = window.ActualHeight;
        Assert.Equal(0, Named<ScrollViewer>(window, "Scroller").ScrollableHeight);
      });
      Assert.InRange(shortHeight, 150, 400);
      Shown(() => new WhatsNewWindow(LongUpdate()), window => {
        Assert.InRange(window.ActualHeight, shortHeight, WhatsNewWindow.MostHeight);
        Assert.True(Named<ScrollViewer>(window, "Scroller").ScrollableHeight > 100);
        // The heading and the buttons stay in view.
        Button ok = Named<Button>(window, "ButtonOk");
        Assert.True(ok.TranslatePoint(new Point(0, ok.ActualHeight), window).Y <= window.ActualHeight - 20);
      });
    }

    [Fact]
    public void The_popup_opens_beside_the_panel_used_last_and_fits_a_small_screen() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          PanelView panel = new PanelView(new AppViewModel().AddPanel("TEST", 100, 100));
          Place(panel);
          Func<Window> oldPanel = ReviewWindow.LastUsedPanel;
          Action<WhatsNewWindow> oldShow = WhatsNewWindow.ShowWindow;
          Func<Window, ScreenInfo> oldScreen = DialogPlacement.ScreenOf;
          List<WhatsNewWindow> shown = new List<WhatsNewWindow>();
          ReviewWindow.LastUsedPanel = () => panel;
          WhatsNewWindow.ShowWindow = shown.Add;
          DialogPlacement.ScreenOf = w => new ScreenInfo("S", new ScreenRect(0, 0, 1200, 750), new ScreenRect(0, 0, 1200, 700), 1.5, true);
          try {
            WhatsNewWindow.ShowFor(LongUpdate());
            WhatsNewWindow window = Assert.Single(shown);
            Assert.Same(panel, window.Owner);
            Assert.True(window.MaxHeight <= 700 / 1.5);
          } finally {
            ReviewWindow.LastUsedPanel = oldPanel;
            WhatsNewWindow.ShowWindow = oldShow;
            DialogPlacement.ScreenOf = oldScreen;
            panel.Close();
            WpfAppHost.Pump();
          }
        });
      }
    }

    [Fact]
    public void The_review_prompt_and_the_popup_never_show_over_each_other() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          Assert.False(WhatsNewWindow.IsDialogOpen());
          WhatsNewWindow popup = new WhatsNewWindow(Update());
          Place(popup);
          Assert.True(ReviewWindow.IsDialogOpen());
          popup.Close();
          WpfAppHost.Pump();
          Assert.False(ReviewWindow.IsDialogOpen());
          ReviewWindow review = new ReviewWindow(fake.Services.Review);
          Place(review);
          Assert.True(WhatsNewWindow.IsDialogOpen());
          review.Close();
          WpfAppHost.Pump();
          Assert.False(WhatsNewWindow.IsDialogOpen());
        });
      }
    }

    // ---- All updates ----

    [Fact]
    public void The_list_has_one_section_per_minor_version_with_each_changes_exact_version() {
      Shown(() => List(Patches, "2.9.3"), window => {
        Assert.StartsWith("What's new", window.Title);
        Assert.Equal(new[] { "2.10", "New", "Ten.", "2.10.0",
          "2.9\u2003you have 2.9.3", "New", "Pins on every panel.", "2.9.3", "Older.", "2.9.0", "Fixed", "A long fix that needs more than one line in the window, also when the window has its first width, so it wraps.", "2.9.3" },
          Texts(Named<FrameworkElement>(window, "Versions")));
        TextBlock heading = Block(window, "2.10");
        Assert.Equal((22.0, FontWeights.SemiBold), (heading.Inlines.OfType<Run>().First().FontSize, heading.Inlines.OfType<Run>().First().FontWeight));
        Run have = Block(window, "2.9\u2003you have 2.9.3").Inlines.OfType<Run>().Last();
        Assert.Equal((12.0, FontWeights.Normal, "you have 2.9.3"), (have.FontSize, have.FontWeight, have.Text));
        Assert.Equal(((SolidColorBrush)window.FindResource("Theme.TextSecondary")).Color, ((SolidColorBrush)have.Foreground).Color);
      });
    }

    private const string Patches = "## [2.10.0]\n### Added\n- Ten.\n## [2.9.3]\n### Added\n- **Pins** on every panel.\n### Fixed\n"
      + "- A long fix that needs more than one line in the window, also when the window has its first width, so it wraps.\n## [2.9.0]\n### Added\n- Older.\n";

    private static TextBlock Block(Window window, string text) {
      return WpfAppHost.VisualDescendants<TextBlock>(Named<FrameworkElement>(window, "Versions")).First(t => TextOf(t) == text);
    }

    [Theory]
    [InlineData(520)]
    [InlineData(360)]
    public void The_versions_line_up_on_the_right_and_the_text_wraps_before_them(double width) {
      Shown(() => List(Patches, "2.9.3"), window => {
        window.Width = width;
        WpfAppHost.Pump();
        StackPanel list = Named<StackPanel>(window, "Versions");
        List<TextBlock> blocks = WpfAppHost.VisualDescendants<TextBlock>(list).ToList();
        List<TextBlock> versions = blocks.Where(t => Regex.IsMatch(TextOf(t), @"^\d+\.\d+\.\d+$")).ToList();
        Assert.Equal(4, versions.Count);
        foreach (TextBlock version in versions) {
          TextBlock text = blocks[blocks.IndexOf(version) - 1];
          Point left = version.TranslatePoint(new Point(0, 0), list);
          Assert.Equal(list.ActualWidth, left.X + version.ActualWidth, 0);
          // On the first line, 14 to the right of the text.
          Assert.InRange(left.Y - text.TranslatePoint(new Point(0, 0), list).Y, 0, 1);
          Assert.True(text.TranslatePoint(new Point(text.ActualWidth, 0), list).X <= left.X - 13.5);
          Assert.Equal((11.0, 17.0), (version.FontSize, version.ActualHeight));
          Assert.Equal(((SolidColorBrush)window.FindResource("Theme.TextSecondary")).Color, ((SolidColorBrush)version.Foreground).Color);
        }
        Assert.True(blocks[blocks.IndexOf(versions.Last()) - 1].ActualHeight >= 34); // it wraps
        Assert.Equal(0, Named<ScrollViewer>(window, "Scroller").ScrollableWidth);
      });
    }

    [Fact]
    public void The_versions_end_where_the_Close_button_ends_and_share_the_texts_baseline() {
      Shown(() => new AllUpdatesWindow(AppChangelog.Read(), Version.Parse(DataExporter.AppVersion())), window => {
        List<TextBlock> blocks = WpfAppHost.VisualDescendants<TextBlock>(Named<StackPanel>(window, "Versions")).ToList();
        TextBlock version = blocks.First(t => Regex.IsMatch(TextOf(t), @"^\d+\.\d+\.\d+$"));
        Button close = Named<Button>(window, "ButtonClose");
        Assert.Equal(close.TranslatePoint(new Point(close.ActualWidth, 0), window).X, version.TranslatePoint(new Point(version.ActualWidth, 0), window).X, 0);
        // Of a wrapped text WPF gives the baseline of the last line, so this takes a change of one line.
        version = blocks.Where((t, i) => i > 0 && Regex.IsMatch(TextOf(t), @"^\d+\.\d+\.\d+$") && blocks[i - 1].ActualHeight < 20).First();
        TextBlock text = blocks[blocks.IndexOf(version) - 1];
        double Baseline(TextBlock t) => t.TranslatePoint(new Point(0, t.BaselineOffset), window).Y;
        Assert.InRange(Baseline(version) - Baseline(text), -0.5, 0.5);
      });
    }

    [Fact]
    public void A_thin_line_is_between_the_sections_only() {
      Shown(() => List(Patches), window => {
        List<Border> sections = Named<StackPanel>(window, "Versions").Children.OfType<Border>().ToList();
        Assert.Equal(new[] { new Thickness(0), new Thickness(0, 1, 0, 0) }, sections.Select(s => s.BorderThickness));
        Assert.Equal(((SolidColorBrush)window.FindResource("Theme.MenuSeparator")).Color, ((SolidColorBrush)sections[1].BorderBrush).Color);
      });
    }

    [Fact]
    public void A_screen_reader_reads_a_change_and_its_version_together() {
      Shown(() => List(Patches, "2.9.3"), window => {
        TextBlock change = Block(window, "Pins on every panel.");
        Assert.Equal("Pins on every panel. Version 2.9.3", UIElementAutomationPeer.CreatePeerForElement(change).GetName());
        // Not read a second time by itself.
        Assert.Null(UIElementAutomationPeer.CreatePeerForElement(Block(window, "2.9.3")));
        Assert.Equal(AutomationHeadingLevel.Level1, AutomationProperties.GetHeadingLevel(Block(window, "2.10")));
        Assert.Equal(AutomationHeadingLevel.Level2, AutomationProperties.GetHeadingLevel(Block(window, "Fixed")));
      });
    }

    [Fact]
    public void The_popup_shows_no_version_beside_its_changes() {
      Shown(() => new WhatsNewWindow(Update(Patches, "2.8.0")), window => {
        string[] texts = Texts(Named<FrameworkElement>(window, "Changes"));
        Assert.Contains("Older.", texts);
        Assert.DoesNotContain(texts, t => Regex.IsMatch(t, @"^\d"));
        TextBlock change = WpfAppHost.VisualDescendants<TextBlock>(Named<FrameworkElement>(window, "Changes")).First(t => TextOf(t) == "Older.");
        Assert.Equal("Older.", UIElementAutomationPeer.CreatePeerForElement(change).GetName());
      });
    }

    [Fact]
    public void The_app_changelog_starts_at_the_running_version_and_ends_at_2_0_0() {
      IReadOnlyList<ChangelogVersion> versions = AppChangelog.Read();
      Assert.Equal(DataExporter.AppVersion(), versions[0].Version.ToString());
      Assert.Equal(new Version(2, 0, 0), versions[versions.Count - 1].Version);
      Assert.Contains(versions[0].Groups.SelectMany(g => g.Items), i => i.Text.Length > 0);
    }

    [Fact]
    public void The_list_scrolls_and_its_footer_has_the_GitHub_link_and_Close() {
      Shown(() => new AllUpdatesWindow(AppChangelog.Read(), Version.Parse(DataExporter.AppVersion())), window => {
        Assert.Equal(520, window.Width);
        Assert.True(Named<ScrollViewer>(window, "Scroller").ScrollableHeight > 500);
        Button older = Named<Button>(window, "ButtonOlder");
        Button close = Named<Button>(window, "ButtonClose");
        Assert.Equal(("Older updates on GitHub", "Close"), (older.Content, close.Content));
        Assert.Same(window.FindResource("StyleLinkButton"), older.Style);
        Assert.Same(window.FindResource("StyleStrongButton"), close.Style);
        Assert.Equal(new Thickness(26), Named<Grid>(window, "FooterContent").Margin);
        Assert.Equal(26, close.ActualHeight, 1);
        Click(close);
        Assert.False(window.IsVisible);
      });
      Shown(() => List(), window => {
        PressEsc(window);
        Assert.False(window.IsVisible);
      });
    }

    [Fact]
    public void Older_updates_opens_the_changelog_on_GitHub() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          AllUpdatesWindow window = List();
          Place(window);
          Click(Named<Button>(window, "ButtonOlder"));
          Assert.Equal("https://github.com/ervingegprifti/mdsho/blob/main/CHANGELOG.md", Assert.Single(fake.Started).FileName);
          window.Close();
          WpfAppHost.Pump();
        });
      }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Opening_the_list_twice_keeps_one_window_with_the_menus_icons(bool solid) {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          Action<AllUpdatesWindow> old = AllUpdatesWindow.ShowWindow;
          List<AllUpdatesWindow> shown = new List<AllUpdatesWindow>();
          AllUpdatesWindow.ShowWindow = w => { shown.Add(w); Place(w); };
          try {
            IconGlyphs icons = new IconGlyphs(solid);
            AllUpdatesWindow.Open(icons);
            shown[0].WindowState = WindowState.Minimized;
            AllUpdatesWindow.Open(icons);
            Assert.Single(shown);
            Assert.Equal(WindowState.Normal, shown[0].WindowState);
            DialogTitleBar bar = Named<DialogTitleBar>(shown[0], "TitleBar");
            AssertAsterisk(shown[0], icons);
            Assert.Equal(icons.Times, bar.CloseGlyph);
            shown[0].Close();
            WpfAppHost.Pump();
            AllUpdatesWindow.Open(icons);
            Assert.Equal(2, shown.Count);
          } finally {
            AllUpdatesWindow.ShowWindow = old;
            foreach (AllUpdatesWindow w in shown.Where(w => w.IsVisible)) { w.Close(); }
            WpfAppHost.Pump();
          }
        });
      }
    }

    // ---- The list is modal, the popup is not ----

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint command);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    private static IntPtr Handle(Window window) {
      return new WindowInteropHelper(window).Handle;
    }

    private static List<AllUpdatesWindow> OpenLists() {
      return Application.Current.Windows.OfType<AllUpdatesWindow>().Where(w => w.IsVisible).ToList();
    }

    /// <summary>
    /// Runs <paramref name="show"/>, which may block in a modal loop, and <paramref name="inside"/> while its window is
    /// open; then closes the <typeparamref name="T"/> windows, so a failed check never leaves the loop running.
    /// </summary>
    private static void While<T>(Action show, Action<T> inside) where T : Window {
      Exception failed = null;
      bool ran = false;
      Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => {
        try {
          ran = true;
          inside(Application.Current.Windows.OfType<T>().Single(w => w.IsVisible));
        } catch (Exception ex) {
          failed = ex;
        } finally {
          foreach (T window in Application.Current.Windows.OfType<T>().Where(w => w.IsVisible).ToList()) { window.Close(); }
        }
      }));
      show();
      Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.SystemIdle);
      if (failed != null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw(); }
      Assert.True(ran);
    }

    private static void WithPanel(Action<PanelView> check) {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          PanelView panel = new PanelView(new AppViewModel().AddPanel("TEST", 100, 100));
          Place(panel);
          try {
            check(panel);
          } finally {
            panel.Close();
            WpfAppHost.Pump();
          }
        });
      }
    }

    [Theory]
    [InlineData("panel menu")]
    [InlineData("tray menu")]
    [InlineData("popup")]
    public void The_list_is_modal_and_shakes_from_every_place_it_opens(string from) {
      WithPanel(panel => {
        Action<Window> oldShake = ModalClickFeedback.Shake;
        List<Window> shaken = new List<Window>();
        ModalClickFeedback.Shake = shaken.Add;
        WhatsNewWindow popup = null;
        try {
          While<AllUpdatesWindow>(() => {
            if (from == "panel menu") { panel.ShowWhatsNew(new IconGlyphs(true)); }
            if (from == "tray menu") {
              using (System.Windows.Forms.ContextMenuStrip menu = App.CreateTrayMenu(null)) {
                menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Single(i => i.Text == "What's new").PerformClick();
              }
            }
            if (from == "popup") {
              popup = new WhatsNewWindow(Update());
              Place(popup);
              Named<Button>(popup, "ButtonAllUpdates").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
          }, list => {
            Assert.Same(list, ModalClickFeedback.OpenDialog);
            Assert.False(IsWindowEnabled(Handle(panel)));
            Assert.True(IsWindowEnabled(Handle(list)));
            Assert.False(popup?.IsVisible == true);
            // What Windows sends for a click on the disabled panel: WM_SETCURSOR, HTERROR, WM_LBUTTONDOWN.
            SendMessage(Handle(panel), 0x20, Handle(panel), new IntPtr(0x0201FFFE));
            Assert.Contains(list, shaken);
          });
          Assert.True(IsWindowEnabled(Handle(panel)));
          Assert.Null(ModalClickFeedback.OpenDialog);
        } finally {
          ModalClickFeedback.Shake = oldShake;
        }
      });
    }

    [Theory]
    [InlineData("Esc")]
    [InlineData("X")]
    [InlineData("Close")]
    public void Esc_X_and_Close_end_the_modal_list(string how) {
      WithPanel(panel => While<AllUpdatesWindow>(() => AllUpdatesWindow.Open(new IconGlyphs(true)), list => {
        Assert.False(IsWindowEnabled(Handle(panel)));
        if (how == "Esc") { PressEsc(list); }
        if (how == "X") { Click(Named<Button>(Named<DialogTitleBar>(list, "TitleBar"), "ButtonClose")); }
        if (how == "Close") { Click(Named<Button>(list, "ButtonClose")); }
        Assert.False(list.IsVisible);
        Assert.True(IsWindowEnabled(Handle(panel)));
      }));
    }

    [Fact]
    public void Choosing_whats_new_while_the_list_is_open_opens_no_second_one() {
      WithPanel(panel => While<AllUpdatesWindow>(() => AllUpdatesWindow.Open(new IconGlyphs(true)), list => {
        list.WindowState = WindowState.Minimized;
        AllUpdatesWindow.Open(new IconGlyphs(true));
        Assert.Same(list, Assert.Single(OpenLists()));
        Assert.Equal(WindowState.Normal, list.WindowState);
        Assert.Same(list, ModalClickFeedback.OpenDialog);
      }));
    }

    [Fact]
    public void The_list_opens_over_another_dialog_like_About_does() {
      WithPanel(panel => While<AboutWindow>(() => ModalClickFeedback.ShowDialog(new AboutWindow()), about => {
        While<AllUpdatesWindow>(() => AllUpdatesWindow.Open(new IconGlyphs(true)), list => {
          Assert.Same(list, ModalClickFeedback.OpenDialog);
          Assert.False(IsWindowEnabled(Handle(about)));
        });
        // Closing the list goes back to the dialog under it.
        Assert.Same(about, ModalClickFeedback.OpenDialog);
        Assert.True(IsWindowEnabled(Handle(about)));
        Assert.False(IsWindowEnabled(Handle(panel)));
      }));
    }

    [Fact]
    public void A_dialog_opened_over_the_list_stays_over_it() {
      WithPanel(panel => While<AllUpdatesWindow>(() => AllUpdatesWindow.Open(new IconGlyphs(true)), list => {
        While<AboutWindow>(() => ModalClickFeedback.ShowDialog(new AboutWindow()), about => {
          AllUpdatesWindow.Open(new IconGlyphs(true));
          WpfAppHost.Pump();
          Assert.Single(OpenLists());
          // The list can't be used under About, so it must not cover it.
          List<IntPtr> above = new List<IntPtr>();
          for (IntPtr h = GetWindow(Handle(list), 3); h != IntPtr.Zero; h = GetWindow(h, 3)) { above.Add(h); }
          Assert.Contains(Handle(about), above);
        });
        Assert.Same(list, ModalClickFeedback.OpenDialog);
      }));
    }

    [Fact]
    public void The_list_stays_over_pinned_panels_like_About() {
      WpfAppHost.Run(() => {
        AboutWindow about = new AboutWindow();
        AllUpdatesWindow list = List();
        WhatsNewWindow popup = new WhatsNewWindow(Update());
        Assert.True(about.Topmost);
        Assert.True(list.Topmost);
        Assert.False(popup.Topmost);
        about.Close();
        list.Close();
        popup.Close();
      });
    }

    [Fact]
    public void The_popup_is_not_modal() {
      WithPanel(panel => {
        Func<Window> oldPanel = ReviewWindow.LastUsedPanel;
        ReviewWindow.LastUsedPanel = () => panel;
        try {
          WhatsNewWindow.ShowFor(Update());
          WhatsNewWindow popup = Application.Current.Windows.OfType<WhatsNewWindow>().Single(w => w.IsVisible);
          Assert.Null(ModalClickFeedback.OpenDialog);
          Assert.True(IsWindowEnabled(Handle(panel)));
          popup.Close();
        } finally {
          ReviewWindow.LastUsedPanel = oldPanel;
        }
      });
    }

    // ---- The title bar icon ----

    /// <summary>The title bar and the window's own icon (taskbar, Alt+Tab) show the asterisk of <paramref name="icons"/>.</summary>
    private static void AssertAsterisk(Window window, IconGlyphs icons) {
      DialogTitleBar bar = Named<DialogTitleBar>(window, "TitleBar");
      System.Windows.Shapes.Path icon = Named<System.Windows.Shapes.Path>(bar, "PathGlyph");
      Assert.Equal(icons.WhatsNew, bar.Glyph);
      Assert.Equal(Visibility.Visible, icon.Visibility);
      Assert.Equal(Visibility.Collapsed, Named<TextBlock>(bar, "TextGlyph").Visibility);
      Assert.Equal(GlyphIcon.CentredShape(icons.WhatsNew, IconGlyphs.WhatsNewFont).ToString(), icon.Data.ToString());
      Assert.Equal(icons.WhatsNew, GlyphIcon.GlyphOf(window.Icon));
    }

    [Theory]
    [InlineData(true, WindowThemeKind.Light)]
    [InlineData(true, WindowThemeKind.Dark)]
    [InlineData(false, WindowThemeKind.Light)]
    [InlineData(false, WindowThemeKind.Dark)]
    public void The_title_asterisk_is_centred_in_its_box_in_the_title_colour(bool popup, WindowThemeKind theme) {
      Shown<Window>(() => popup ? new WhatsNewWindow(Update()) : List(), window => {
        try {
          WindowThemes.Apply(theme);
          WpfAppHost.Pump();
          DialogTitleBar bar = Named<DialogTitleBar>(window, "TitleBar");
          System.Windows.Shapes.Path icon = Named<System.Windows.Shapes.Path>(bar, "PathGlyph");
          TextBlock title = Named<TextBlock>(bar, "TextTitle");
          Assert.Equal((16.0, 16.0), (icon.ActualWidth, icon.ActualHeight));
          // The same box as the glyph of the other windows: 12 from the left, 8 before the title.
          Assert.Equal(new Point(12, 8), icon.TranslatePoint(new Point(0, 0), bar));
          Assert.Equal(36, title.TranslatePoint(new Point(0, 0), bar).X, 1);
          Rect drawn = icon.RenderedGeometry.Bounds;
          Assert.Equal(8, drawn.X + drawn.Width / 2, 2);
          Assert.Equal(8, drawn.Y + drawn.Height / 2, 2);
          Assert.Equal(14, Math.Max(drawn.Width, drawn.Height), 2);
          Color strong = ((SolidColorBrush)window.FindResource("Theme.TextStrong")).Color;
          Assert.Equal(strong, ((SolidColorBrush)icon.Fill).Color);
          Assert.Equal(strong, ((SolidColorBrush)title.Foreground).Color);
        } finally {
          WindowThemes.Apply(WindowThemeKind.Light);
        }
      });
    }

    [Fact]
    public void Other_title_bars_keep_their_glyph() {
      WpfAppHost.Run(() => {
        AboutWindow about = new AboutWindow();
        Place(about);
        DialogTitleBar bar = Named<DialogTitleBar>(about, "TitleBar");
        TextBlock glyph = Named<TextBlock>(bar, "TextGlyph");
        Assert.Equal((new IconGlyphs(true).Info, Visibility.Visible), (glyph.Text, glyph.Visibility));
        Assert.Equal(new Point(12, 8), glyph.TranslatePoint(new Point(0, 0), bar));
        Assert.Equal(36, Named<TextBlock>(bar, "TextTitle").TranslatePoint(new Point(0, 0), bar).X, 1);
        Assert.Equal(Visibility.Collapsed, Named<System.Windows.Shapes.Path>(bar, "PathGlyph").Visibility);
        about.Close();
        WpfAppHost.Pump();
      });
    }

    // ---- The menu icon ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_asterisk_is_centred_and_as_big_as_the_other_icons(bool solid) {
      WpfAppHost.Run(() => {
        string glyph = new IconGlyphs(solid).WhatsNew;
        Assert.False(string.IsNullOrWhiteSpace(glyph));
        Assert.NotEqual(glyph, new IconGlyphs(!solid).WhatsNew);
        // The other icons are 14 px in the 16 px box.
        Rect bounds = GlyphIcon.CentredShape(glyph, IconGlyphs.WhatsNewFont).Bounds;
        Assert.Equal(8, bounds.X + bounds.Width / 2, 2);
        Assert.Equal(8, bounds.Y + bounds.Height / 2, 2);
        Assert.Equal(14, Math.Max(bounds.Width, bounds.Height), 2);
        Assert.True(Math.Min(bounds.Width, bounds.Height) > 12);
      });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tray_draws_the_asterisk_centred_too(bool solid) {
      WpfAppHost.Run(() => {
        string glyph = new IconGlyphs(solid).WhatsNew;
        using (System.Drawing.Bitmap bitmap = GlyphIcon.ToBitmap(glyph, 32, null, IconGlyphs.WhatsNewFont)) {
          Assert.Equal(glyph, GlyphIcon.GlyphOf(bitmap));
          List<(int X, int Y)> inked = (from x in Enumerable.Range(0, 32) from y in Enumerable.Range(0, 32) where bitmap.GetPixel(x, y).A > 60 select (x, y)).ToList();
          Assert.NotEmpty(inked);
          Assert.InRange(inked.Min(p => p.X) + inked.Max(p => p.X), 30, 32);
          Assert.InRange(inked.Min(p => p.Y) + inked.Max(p => p.Y), 30, 32);
          Assert.InRange(inked.Max(p => p.Y) - inked.Min(p => p.Y) + 1, 26, 30);
        }
      });
    }

    // ---- Pictures ----

    /// <summary>
    /// Saves pictures of both windows and both menus, light and dark, for review. Does nothing unless the
    /// MDSHO_SCREENSHOT_DIR environment variable names an existing folder.
    /// </summary>
    [Fact]
    public void Render_pictures_when_asked() {
      string folder = Environment.GetEnvironmentVariable("MDSHO_SCREENSHOT_DIR");
      if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { return; }
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          object oldFont = Application.Current.Resources["IconFont"];
          // Outside MDSHO.exe the icon font's application pack URI finds nothing; point it at the MDSHO assembly for the pictures only.
          FontFamily iconFont = new FontFamily(new Uri("pack://application:,,,/MDSHO;component/"), "./Assets/Fonts/#MDSHOFont");
          Application.Current.Resources["IconFont"] = iconFont;
          Version current = Version.Parse(DataExporter.AppVersion());
          IReadOnlyList<ChangelogVersion> log = AppChangelog.Read();
          try {
            foreach (WindowThemeKind theme in new[] { WindowThemeKind.Light, WindowThemeKind.Dark }) {
              WindowThemes.Apply(theme);
              string end = "-" + theme.ToString().ToLowerInvariant() + ".png";
              foreach ((string name, string from) in new[] { ("popup-short", "2.5.3"), ("popup-middle", "2.4.0"), ("popup-long", "2.2.4") }) {
                Picture(new WhatsNewWindow(new WhatsNewUpdate(from, current.ToString(), Changelog.Since(log, Version.Parse(from), current))), iconFont, Path.Combine(folder, name + end));
              }
              AllUpdatesWindow list = new AllUpdatesWindow(log, current);
              Picture(list, iconFont, Path.Combine(folder, "all-updates" + end));
              Picture(new AllUpdatesWindow(log, current), iconFont, Path.Combine(folder, "all-updates-2.2" + end), window => {
                FrameworkElement section = Named<StackPanel>(window, "Versions").Children.OfType<FrameworkElement>()
                  .First(s => WpfAppHost.VisualDescendants<TextBlock>(s).Any(t => TextOf(t) == "2.2"));
                Named<ScrollViewer>(window, "Scroller").ScrollToVerticalOffset(section.TranslatePoint(new Point(0, 0), Named<StackPanel>(window, "Versions")).Y - 60);
              });
              Picture(new AllUpdatesWindow(log, current) { Width = 360 }, iconFont, Path.Combine(folder, "all-updates-narrow" + end));
              foreach (bool solid in new[] { true, false }) {
                MenuPictures(solid, iconFont, folder, (solid ? "-solid" : "-outline") + end);
              }
            }
          } finally {
            Application.Current.Resources["IconFont"] = oldFont;
            WindowThemes.Apply(WindowThemeKind.Light);
            WpfAppHost.Pump();
          }
        });
      }
    }

    private static void Picture(Window window, FontFamily iconFont, string path, Action<Window> before = null) {
      Place(window);
      try {
        before?.Invoke(window);
        UseIconFont(window, iconFont);
        Save((FrameworkElement)VisualTreeHelper.GetChild(window, 0), path);
      } finally {
        window.Close();
        WpfAppHost.Pump();
      }
    }

    private static void UseIconFont(DependencyObject root, FontFamily iconFont) {
      foreach (TextBlock text in WpfAppHost.VisualDescendants<TextBlock>(root).Where(t => t.FontFamily.Source.Contains("MDSHOFont"))) {
        text.FontFamily = iconFont;
      }
      foreach (Button button in WpfAppHost.VisualDescendants<Button>(root).Where(t => t.FontFamily.Source.Contains("MDSHOFont"))) {
        button.FontFamily = iconFont;
      }
      WpfAppHost.Pump();
    }

    private static void MenuPictures(bool solid, FontFamily iconFont, string folder, string end) {
      PanelViewModel panel = new AppViewModel().AddPanel("TEST", 100, 100);
      panel.Appearance.Icons.SolidIcons = solid;
      PanelView view = new PanelView(panel);
      Place(view);
      try {
        ContextMenu menu = Named<FrameworkElement>(view, "GridHeader").ContextMenu;
        menu.PlacementTarget = view;
        menu.IsOpen = true;
        WpfAppHost.Pump();
        MenuItem mdsho = Named<MenuItem>(view, "MenuItemHeaderMdsho");
        mdsho.IsSubmenuOpen = true;
        WpfAppHost.Pump();
        // The submenu fades in: wait until it is whole.
        for (DateTime end2 = DateTime.UtcNow.AddMilliseconds(600); DateTime.UtcNow < end2;) { WpfAppHost.Pump(); System.Threading.Thread.Sleep(20); }
        MenuItem about = Named<MenuItem>(view, "MenuItemHeaderAbout");
        DependencyObject root = about;
        while (VisualTreeHelper.GetParent(root) is DependencyObject parent) { root = parent; }
        UseIconFont(root, iconFont);
        Save((FrameworkElement)root, Path.Combine(folder, "title-menu" + end));
        menu.IsOpen = false;
        WpfAppHost.Pump();
      } finally {
        view.Close();
        WpfAppHost.Pump();
      }
      using (System.Windows.Forms.ContextMenuStrip tray = App.CreateTrayMenu(null, () => new IconGlyphs(solid))) {
        tray.CreateControl();
        tray.PerformLayout();
        using (System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(tray.Width, tray.Height)) {
          tray.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, tray.Width, tray.Height));
          bitmap.Save(Path.Combine(folder, "tray-menu" + end), System.Drawing.Imaging.ImageFormat.Png);
        }
      }
    }

    // Twice the size, so small text and icons can be judged.
    private static void Save(FrameworkElement element, string path) {
      double width = element.ActualWidth, height = element.ActualHeight;
      RenderTargetBitmap bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * 2), (int)Math.Ceiling(height * 2), 192, 192, PixelFormats.Pbgra32);
      DrawingVisual visual = new DrawingVisual();
      using (DrawingContext dc = visual.RenderOpen()) {
        dc.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, width, height));
      }
      bitmap.Render(visual);
      PngBitmapEncoder encoder = new PngBitmapEncoder();
      encoder.Frames.Add(BitmapFrame.Create(bitmap));
      using (FileStream fs = File.Create(path)) { encoder.Save(fs); }
    }
  }
}
