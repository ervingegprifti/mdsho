using System;
using MDSHO.Common;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Tray menu, window title menu and About window after the menu clean-up: no "MDSHO" in the labels, Rate / Share in the
  /// title menu and the About window (with icons), and "Browse app data" in both menus. Explorer is never really opened.
  /// </summary>
  public class AppMenuTests {

    /// <summary>Replaces the Explorer seam with a recorder for the duration of the test.</summary>
    private sealed class OpenedFolders : IDisposable {
      private readonly FakeAppServices services = new FakeAppServices();
      public List<string> Paths => services.OpenedFolders;
      public void Dispose() {
        services.Dispose();
      }
    }

    private static void OnStaThread(Action body) {
      Exception failure = null;
      Thread thread = new Thread(() => {
        try {
          body();
        } catch (Exception ex) {
          failure = ex;
        }
      });
      thread.SetApartmentState(ApartmentState.STA);
      thread.Start();
      thread.Join();
      if (failure != null) {
        throw new Exception("STA body failed: " + failure, failure);
      }
    }

    private static List<string> TrayTexts() {
      List<string> texts = null;
      OnStaThread(() => {
        using (System.Windows.Forms.ContextMenuStrip menu = App.CreateTrayMenu(null)) {
          texts = menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Select(i => i.Text).ToList();
        }
      });
      return texts;
    }

    /// <summary>The tray items top to bottom, with "-" for a separator.</summary>
    private static List<string> TrayLayout() {
      List<string> layout = null;
      OnStaThread(() => {
        using (System.Windows.Forms.ContextMenuStrip menu = App.CreateTrayMenu(null)) {
          layout = menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Select(i => i is System.Windows.Forms.ToolStripSeparator ? "-" : i.Text).ToList();
        }
      });
      return layout;
    }

    [Fact]
    public void Tray_menu_has_the_most_used_items_first_and_Exit_last() {
      Assert.Equal(new[] {
        "Bring panels to front", "New panel", "-",
        "Bring panels to this screen", "Bring other windows to this screen", "Screen setups", "-",
        "Settings...", "Start with Windows", "-",
        "Browse app data", "What's new", "About", "Restart MDSHO", "Exit MDSHO"
      }, TrayLayout());
    }

    [Fact]
    public void Tray_menu_has_no_rate_or_share_and_calls_its_own_windows_panels() {
      List<string> texts = TrayTexts();
      Assert.DoesNotContain(texts, t => t.StartsWith("Rate") || t.StartsWith("Share"));
      // "window" only for other apps' windows; MDSHO's own are panels.
      Assert.Equal(new[] { "Bring other windows to this screen", "Start with Windows" }, texts.Where(t => t.Contains("window", StringComparison.OrdinalIgnoreCase)).ToArray());
    }

    /// <summary>Two screens: the primary one, and another where the mouse pointer and every window are.</summary>
    private sealed class TwoScreens : IScreenService {
      public static readonly ScreenRect PrimaryWork = new ScreenRect(0, 0, 1920, 1040);
      public static readonly ScreenRect OtherWork = new ScreenRect(-2560, 0, 2560, 1400);
      public readonly ScreenInfo Primary = new ScreenInfo("PRIMARY", new ScreenRect(0, 0, 1920, 1080), PrimaryWork, 1.0, true);
      public readonly ScreenInfo Other = new ScreenInfo("OTHER", new ScreenRect(-2560, 0, 2560, 1440), OtherWork, 1.0, false);
      public IList<ScreenInfo> AllScreens() { return new[] { Primary, Other }; }
      public ScreenInfo PrimaryScreen() { return Primary; }
      public ScreenInfo ScreenFromHandle(IntPtr windowHandle) { return Other; }
      public ScreenInfo ScreenAtCursor() { return Other; }
    }

    /// <summary>
    /// Runs <paramref name="click"/> with fake other windows and screens; gives what moved and the messages shown. The click
    /// gets an action that puts the fake message box in place: call it right before clicking, since creating the App or a
    /// temp database sets its own. An error window is recorded as a message instead of opening.
    /// </summary>
    private static (List<(IntPtr Handle, ScreenRect Bounds)> Moves, List<string> Shown) BringOtherWindows(Action<Action> click) {
      Action<string, string> oldShow = MDSHO.ViewModels.Dialogs.ShowMessage;
      Action<ErrorWindow> oldError = ErrorDialog.ShowWindow;
      List<string> shown = new List<string>();
      try {
        using (FakeAppServices services = new FakeAppServices()) {
          BringWindowsTests.FakeOtherWindows windows = new BringWindowsTests.FakeOtherWindows();
          windows.Windows.Add(new OtherWindow((IntPtr)11, "On a screen", new ScreenRect(100, 100, 800, 600), false));
          windows.Windows.Add(new OtherWindow((IntPtr)12, "Lost", new ScreenRect(-32000, -32000, 640, 480), false));
          services.Services.OtherWindows = windows;
          services.Services.Screens = new TwoScreens();
          ErrorDialog.ShowWindow = window => shown.Add("Error|" + window.Title);
          click(() => MDSHO.ViewModels.Dialogs.ShowMessage = (message, caption) => shown.Add(caption + "|" + message));
          return (windows.Moves, shown);
        }
      } finally {
        MDSHO.ViewModels.Dialogs.ShowMessage = oldShow;
        ErrorDialog.ShowWindow = oldError;
      }
    }

    [Fact]
    public void Tray_bring_other_windows_moves_every_window_to_the_primary_screen_and_says_how_many() {
      var (moves, shown) = BringOtherWindows(fakeMessages => OnStaThread(() => {
        using (System.Windows.Forms.ContextMenuStrip menu = App.CreateTrayMenu(null)) {
          fakeMessages();
          menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Single(i => i.Text == "Bring other windows to this screen").PerformClick();
        }
      }));
      // The tray only shows on the main taskbar, so "this screen" is the primary one, not the one with the mouse pointer.
      Assert.Equal(new[] { (IntPtr)11, (IntPtr)12 }, moves.Select(m => m.Handle));
      Assert.All(moves, m => Assert.True(TwoScreens.PrimaryWork.Contains(m.Bounds), m.Bounds + " is not on the primary screen"));
      Assert.Equal(new[] { "Bring other windows to this screen|Moved 2 windows to this screen." }, shown);
    }

    [Fact]
    public void Title_menu_bring_other_windows_moves_every_window_to_the_panel_screen() {
      var (moves, shown) = BringOtherWindows(fakeMessages => WithTitleMenu((menu, view) => {
        fakeMessages();
        Item(menu, "MenuItemHeaderBringOtherWindows").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
      }));
      Assert.Equal(new[] { (IntPtr)11, (IntPtr)12 }, moves.Select(m => m.Handle));
      Assert.All(moves, m => Assert.True(TwoScreens.OtherWork.Contains(m.Bounds), m.Bounds + " is not on the panel's screen"));
      Assert.Equal(new[] { "Bring other windows to this screen|Moved 2 windows to this screen." }, shown);
    }

    [Fact]
    public void Title_menu_bring_panels_gathers_the_panels_on_the_panel_screen() {
      using (FakeAppServices services = new FakeAppServices()) {
        TwoScreens screens = new TwoScreens();
        services.Services.Screens = screens;
        WithTitleMenu((menu, view) => {
          PanelViewModel panelVm = (PanelViewModel)view.DataContext;
          PanelViewModel second = panelVm.AppViewModel.AddPanel("GONE", 9000, 9000);
          Item(menu, "MenuItemHeaderBringPanels").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
          WpfAppHost.Pump();
          foreach (PanelViewModel w in new[] { panelVm, second }) {
            Assert.Equal("OTHER", w.ScreenDeviceName);
            Assert.True(screens.Other.BoundsDip.Contains(new ScreenPoint(w.Left, w.Top)), "panel " + w.ID + " is not on the panel's screen");
          }
        });
      }
    }

    [Fact]
    public void Title_menu_has_the_bring_windows_items_under_all_panels() {
      WithTitleMenu((menu, view) => {
        List<string> items = menu.Items.Cast<object>().Select(Describe).ToList();
        int all = items.IndexOf("All panels");
        Assert.Equal(new[] { "All panels", "New panel", "Blur", "Bring panels to this screen", "Bring other windows to this screen" },
          items.Skip(all).Take(5).ToArray());
      });
    }

    [Fact]
    public void The_app_services_use_the_real_other_windows_service_by_default() {
      Assert.IsType<MDSHO.Infrastructure.OtherWindowsService>(MDSHO.Helpers.AppServices.Defaults().OtherWindows);
    }

    [Fact]
    public void Tray_browse_app_data_opens_the_folder_with_the_database_and_shortcuts() {
      using (TempDb db = new TempDb(false))
      using (OpenedFolders opened = new OpenedFolders()) {
        OnStaThread(() => {
          using (System.Windows.Forms.ContextMenuStrip menu = App.CreateTrayMenu(null)) {
            System.Windows.Forms.ToolStripItem browse = menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Single(i => i.Text == "Browse app data");
            browse.PerformClick();
          }
        });
        Assert.Equal(new[] { db.Folder }, opened.Paths);
      }
    }

    /// <summary>Builds a real window off screen over a temp database and gives its title (header) context menu.</summary>
    private static void WithTitleMenu(Action<ContextMenu, PanelView> check) {
      WpfAppHost.Run(() => {
        using (TempDb db = new TempDb()) {
          AppViewModel appVm = ViewModelFactory.CreateAppViewModel();
          PanelViewModel panelVm = appVm.Panels[0];
          PanelView view = new PanelView(panelVm) { ShowActivated = false, ShowInTaskbar = false };
          view.Left = -10000;
          view.Top = -10000;
          try {
            view.Show();
            view.Left = -10000;
            view.Top = -10000;
            view.UpdateLayout();
            WpfAppHost.Pump();
            ContextMenu menu = ((FrameworkElement)view.FindName("GridHeader")).ContextMenu;
            Assert.NotNull(menu);
            check(menu, view);
          } finally {
            view.Close();
            WpfAppHost.Pump();
          }
        }
      });
    }

    private static string Describe(object item) {
      if (item is Separator) {
        return "-";
      }
      return (string)((MenuItem)item).Header;
    }

    [Fact]
    public void Title_menu_tail_has_settings_the_MDSHO_submenu_and_exit() {
      WithTitleMenu((menu, view) => {
        List<string> items = menu.Items.Cast<object>().Where(i => !(i is FrameworkElement f) || f.Visibility != Visibility.Collapsed || i is Separator).Select(Describe).ToList();
        int settings = items.IndexOf("Settings...");
        Assert.True(settings > 0, "Settings missing: " + string.Join(" | ", items));
        Assert.Equal(new[] { "Settings...", "MDSHO", "-" }, items.Skip(settings).Take(3).ToArray());
        Assert.Equal("Exit MDSHO", items.Last());
        MenuItem mdsho = Item(menu, "MenuItemHeaderMdsho");
        Assert.Equal(new[] { "Rate...", "Share...", "Support MDSHO...", "-", "Browse app data", "What's new", "About" }, mdsho.Items.Cast<object>().Select(Describe).ToArray());
        // Export and Restore live in Settings > Backups now.
        Assert.DoesNotContain("Export data...", items);
        Assert.DoesNotContain("Import data...", items);
        // At the top level only the MDSHO submenu, Restart and Exit name the product (no "Rate MDSHO" / "Share MDSHO").
        Assert.Equal(new[] { "MDSHO", "Restart MDSHO", "Exit MDSHO" }, items.Where(text => text.Contains("MDSHO")).ToArray());
      });
    }

    /// <summary>
    /// With only one panel (not a clone) both "Close this clone" and "Delete panel..." are hidden; the separators around
    /// them must not then show up as two lines next to each other.
    /// </summary>
    [Fact]
    public void Title_menu_with_one_panel_has_no_doubled_separator() {
      WithTitleMenu((menu, view) => {
        menu.DataContext = view.DataContext; // what opening the menu does: its items bind to the window
        WpfAppHost.Pump();
        view.UpdateHeaderMenuItems();
        List<string> visible = menu.Items.Cast<object>()
          .Where(i => !(i is FrameworkElement f) || f.Visibility != Visibility.Collapsed)
          .Select(Describe).ToList();
        Assert.DoesNotContain("Delete panel...", visible);
        Assert.DoesNotContain("Close this clone", visible);
        for (int i = 1; i < visible.Count; i++) {
          Assert.False(visible[i] == "-" && visible[i - 1] == "-", "Two separators in a row: " + string.Join(" | ", visible));
        }
      });
    }

    [Fact]
    public void Footer_button_styles_are_gone() {
      Assert.Null(typeof(PanelViewModel).GetProperty("FooterMostRightButtonCornerRadius"));
      WithTitleMenu((menu, view) => {
        Assert.Null(view.TryFindResource("StyleFooterButton"));
        Assert.Null(view.TryFindResource("StyleFooterMostRightButton"));
        Assert.Null(view.TryFindResource("StyleFooterMostLeftButton"));
        Assert.Null(view.TryFindResource("StyleFooterButtonPRO"));
      });
    }

    // Finds an item in the menu or in one of its submenus (MDSHO).
    private static MenuItem Item(ContextMenu menu, string name) {
      return AllItems(menu).Single(i => i.Name == name);
    }

    private static IEnumerable<MenuItem> AllItems(ContextMenu menu) {
      return menu.Items.OfType<MenuItem>().SelectMany(i => new[] { i }.Concat(i.Items.OfType<MenuItem>()));
    }

    [Theory]
    [InlineData("MenuItemHeaderBringPanels", "Appearance.Icons.Desktop")]
    [InlineData("MenuItemHeaderBringOtherWindows", "Appearance.Icons.Desktop")]
    [InlineData("MenuItemHeaderBrowseAppData", "Appearance.Icons.Folder")]
    [InlineData("MenuItemHeaderRate", "Appearance.Icons.Star")]
    [InlineData("MenuItemHeaderShare", "Appearance.Icons.Share")]
    [InlineData("MenuItemHeaderSupport", "Appearance.Icons.Heart")]
    [InlineData("MenuItemHeaderAbout", "Appearance.Icons.Info")]
    [InlineData("MenuItemHeaderExitMdsho", "Appearance.Icons.Times")]
    public void Title_menu_items_have_their_font_icons(string name, string iconPath) {
      WithTitleMenu((menu, view) => {
        TextBlock icon = Assert.IsType<TextBlock>(Item(menu, name).Icon);
        BindingExpression binding = BindingOperations.GetBindingExpression(icon, TextBlock.TextProperty);
        Assert.NotNull(binding);
        Assert.Equal(iconPath, binding.ParentBinding.Path.Path);
        Assert.Equal(Application.Current.FindResource("StyleMenuItemFontIcon"), icon.Style);
      });
    }

    [Fact]
    public void Title_menu_whats_new_has_the_asterisk_and_opens_the_list_with_the_panels_icons() {
      WithTitleMenu((menu, view) => {
        MenuItem item = Item(menu, "MenuItemHeaderWhatsNew");
        System.Windows.Shapes.Path icon = Assert.IsType<System.Windows.Shapes.Path>(item.Icon);
        BindingExpression binding = BindingOperations.GetBindingExpression(icon, System.Windows.Shapes.Path.DataProperty);
        Assert.Equal("Appearance.Icons.WhatsNew", binding.ParentBinding.Path.Path);
        Assert.Equal(Application.Current.FindResource("StyleMenuItemWhatsNewIcon"), icon.Style);
        IconGlyphs opened = null;
        view.ShowWhatsNew = icons => opened = icons;
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Same(((PanelViewModel)view.DataContext).Appearance.Icons, opened);
      });
    }

    [Fact]
    public void Tray_whats_new_opens_the_list() {
      WpfAppHost.Run(() => {
        Action<AllUpdatesWindow> old = AllUpdatesWindow.ShowWindow;
        AllUpdatesWindow shown = null;
        AllUpdatesWindow.ShowWindow = w => shown = w;
        try {
          using (System.Windows.Forms.ContextMenuStrip menu = App.CreateTrayMenu(null)) {
            menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Single(i => i.Text == "What's new").PerformClick();
          }
          Assert.NotNull(shown);
        } finally {
          AllUpdatesWindow.ShowWindow = old;
          shown?.Close();
        }
      });
    }

    [Fact]
    public void Title_menu_restart_has_no_icon() {
      WithTitleMenu((menu, view) => Assert.Null(Item(menu, "MenuItemHeaderRestartMdsho").Icon));
    }

    [Fact]
    public void Title_menu_browse_app_data_opens_the_folder_with_the_database_and_shortcuts() {
      using (OpenedFolders opened = new OpenedFolders()) {
        string expected = null;
        WithTitleMenu((menu, view) => {
          expected = System.IO.Path.GetDirectoryName(MDSHO.Common.Paths.GetAppDataLocalDatabaseFilePath());
          Item(menu, "MenuItemHeaderBrowseAppData").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        });
        Assert.Equal(new[] { expected }, opened.Paths);
      }
    }

    [Fact]
    public void Title_menu_support_opens_the_support_page() {
      using (FakeAppServices services = new FakeAppServices()) {
        WithTitleMenu((menu, view) => {
          Item(menu, "MenuItemHeaderSupport").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
          WpfAppHost.Pump();
        });
        Assert.Equal(new[] { new Uri(AppConstants.SupportUrl) }, services.Launched);
      }
    }

    /// <summary>Shows the About window off screen, runs <paramref name="check"/> on it, then closes it.</summary>
    private static void WithAboutWindow(Action<AboutWindow> check) {
      WpfAppHost.Run(() => {
        AboutWindow window = new AboutWindow {
          WindowStartupLocation = WindowStartupLocation.Manual,
          Left = -10000,
          Top = -10000,
          ShowActivated = false,
          ShowInTaskbar = false
        };
        window.Show();
        try {
          WpfAppHost.Pump();
          check(window);
        } finally {
          window.Close();
        }
      });
    }

    private static string TextOf(Hyperlink link) {
      return new TextRange(link.ContentStart, link.ContentEnd).Text.Trim();
    }

    /// <summary>The Support row: under Microsoft Store, label "Support:", a solid heart, then the link (theme link colour).</summary>
    [Fact]
    public void About_has_a_support_row_under_the_store_row() {
      WithAboutWindow(window => {
        Hyperlink link = (Hyperlink)window.FindName("HyperlinkSupport");
        Assert.Equal("Support MDSHO", TextOf(link));
        Assert.Equal("Support MDSHO's development", link.ToolTip);
        Assert.Equal("Theme.Link", ResourceKeyOf(link, TextElement.ForegroundProperty));
        TextBlock icon = (TextBlock)window.FindName("TextBlockSupportIcon");
        Assert.Equal(new IconGlyphs(true).Heart, icon.Text);
        Assert.Equal(Application.Current.FindResource("IconFont"), icon.FontFamily);
        // The row's label is "Support: " in the row right after "Microsoft Store: ".
        Grid grid = (Grid)window.FindName("GridAboutLabels");
        Label store = grid.Children.OfType<Label>().Single(l => "Microsoft Store: ".Equals(l.Content));
        Label support = grid.Children.OfType<Label>().Single(l => "Support: ".Equals(l.Content));
        Assert.Equal(Grid.GetRow(store) + 1, Grid.GetRow(support));
        Assert.Equal(grid.RowDefinitions.Count - 1, Grid.GetRow(support));
        Assert.Equal(Grid.GetRow(support), Grid.GetRow((UIElement)LogicalTreeHelper.GetParent(icon)));
      });
    }

    [Fact]
    public void About_support_opens_the_support_page() {
      using (FakeAppServices services = new FakeAppServices()) {
        WithAboutWindow(window => {
          ((Hyperlink)window.FindName("HyperlinkSupport")).RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));
          WpfAppHost.Pump();
        });
        Assert.Equal(new[] { new Uri(AppConstants.SupportUrl) }, services.Launched);
      }
    }

    /// <summary>The resource key of a DynamicResource set on the element, or null.</summary>
    private static object ResourceKeyOf(DependencyObject element, DependencyProperty property) {
      object local = element.ReadLocalValue(property);
      System.Reflection.PropertyInfo key = local?.GetType().GetProperty("ResourceKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
      return key?.GetValue(local);
    }

    [Fact]
    public void About_links_are_rate_and_share_with_solid_icons() {
      WithAboutWindow(window => {
        IconGlyphs solid = new IconGlyphs(true);
        Assert.Equal("Rate", TextOf((Hyperlink)window.FindName("HyperlinkRate")));
        Assert.Equal("Share", TextOf((Hyperlink)window.FindName("HyperlinkShare")));
        TextBlock rateIcon = (TextBlock)window.FindName("TextBlockRateIcon");
        TextBlock shareIcon = (TextBlock)window.FindName("TextBlockShareIcon");
        Assert.Equal(solid.Star, rateIcon.Text);
        Assert.Equal(solid.Share, shareIcon.Text);
        FontFamily iconFont = (FontFamily)Application.Current.FindResource("IconFont");
        Assert.Equal(iconFont, rateIcon.FontFamily);
        Assert.Equal(iconFont, shareIcon.FontFamily);
        // Icon in front of its link: the icon's left edge is left of the link's label.
        DependencyObject rateLabel = (Hyperlink)window.FindName("HyperlinkRate");
        while (rateLabel != null && rateLabel is not Label) {
          rateLabel = LogicalTreeHelper.GetParent(rateLabel);
        }
        Assert.NotNull(rateLabel);
        Assert.True(rateIcon.TranslatePoint(new Point(0, 0), (UIElement)rateLabel).X < 0, "The Rate icon should be in front of the Rate link.");
      });
    }
    /// <summary>
    /// Saves about-rate-share.png (About window, top part) and title-menu.png (the title menu, laid out without opening a
    /// popup). Does nothing unless the MDSHO_SCREENSHOT_DIR environment variable names an existing folder.
    /// </summary>
    [Fact]
    public void Render_pictures_when_asked() {
      string folder = Environment.GetEnvironmentVariable("MDSHO_SCREENSHOT_DIR");
      if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { return; }
      object oldFont = null;
      WpfAppHost.Run(() => {
        // Outside MDSHO.exe the icon font's application pack URI finds nothing; point it at the MDSHO assembly for the pictures only.
        oldFont = Application.Current.Resources["IconFont"];
        Application.Current.Resources["IconFont"] = new FontFamily(new Uri("pack://application:,,,/MDSHO;component/"), "./Assets/Fonts/#MDSHOFont");
      });
      try {
        WithAboutWindow(window => {
          FrameworkElement top = (FrameworkElement)((Hyperlink)window.FindName("HyperlinkRate")).Parent;
          while (top != null && !(top is StackPanel panel && panel.Background == Brushes.White)) {
            top = (FrameworkElement)(LogicalTreeHelper.GetParent(top) ?? VisualTreeHelper.GetParent(top));
          }
          Save(top ?? (FrameworkElement)VisualTreeHelper.GetChild(window, 0), Path.Combine(folder, "about-rate-share.png"));
        });
        WithTitleMenu((menu, view) => {
          menu.DataContext = view.DataContext;
          try {
            // The menu style captured the font when App.xaml loaded; give the icons the picture font directly (this view is thrown away).
            foreach (TextBlock icon in AllItems(menu).Select(i => i.Icon).OfType<TextBlock>()) {
              icon.FontFamily = (FontFamily)Application.Current.Resources["IconFont"];
            }
            menu.ApplyTemplate();
            menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            menu.Arrange(new Rect(menu.DesiredSize));
            menu.UpdateLayout();
            WpfAppHost.Pump();
            Save(menu, Path.Combine(folder, "title-menu.png"));
          } finally {
            menu.ClearValue(FrameworkElement.DataContextProperty);
          }
        });
      } finally {
        WpfAppHost.Run(() => Application.Current.Resources["IconFont"] = oldFont);
      }
    }

    private static void Save(FrameworkElement element, string path) {
      element.UpdateLayout();
      double width = element.ActualWidth;
      double height = element.ActualHeight;
      RenderTargetBitmap bitmap = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(height), 96, 96, PixelFormats.Pbgra32);
      DrawingVisual visual = new DrawingVisual();
      using (DrawingContext dc = visual.RenderOpen()) {
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
        dc.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, width, height));
      }
      bitmap.Render(visual);
      PngBitmapEncoder encoder = new PngBitmapEncoder();
      encoder.Frames.Add(BitmapFrame.Create(bitmap));
      using (FileStream fs = File.Create(path)) { encoder.Save(fs); }
    }
  }
}
