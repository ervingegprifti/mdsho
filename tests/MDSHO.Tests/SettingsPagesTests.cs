using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The Settings window's pages: a list on the left (General, Appearance, Backups, Sync) and the chosen page on the
  /// right. Settings opens on the page used last, saved in AppSettings.
  /// </summary>
  public class SettingsPagesTests {

    private static readonly string[] PageNames = { "General", "Appearance", "Backups", "Sync" };

    // The headings each page shows, in order.
    private static readonly Dictionary<string, string[]> PageHeadings = new Dictionary<string, string[]> {
      ["General"] = new[] { "General" },
      ["Appearance"] = new[] { "Appearance" },
      ["Backups"] = new[] { "Backups" },
      ["Sync"] = new[] { "Sync shortcuts between PCs" },
    };

    private static SettingsWindow Open() {
      DesktopWindowViewModel w = new AppViewModel().AddWindow("TEST", 100, 100);
      SettingsWindow settings = new SettingsWindow(w) {
        WindowStartupLocation = WindowStartupLocation.Manual,
        Left = -10000,
        Top = -10000,
        ShowActivated = false,
        ShowInTaskbar = false
      };
      settings.Show();
      WpfAppHost.Pump();
      return settings;
    }

    private static void WithSettings(Action<SettingsWindow> check) {
      WpfAppHost.Run(() => {
        SettingsWindow settings = Open();
        try {
          check(settings);
        } finally {
          settings.Close();
          WindowThemes.Apply(WindowThemeKind.Light);
          WpfAppHost.Pump();
        }
      });
    }

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    private static ListBox Pages(Window window) {
      return Named<ListBox>(window, "ListSettingsPages");
    }

    private static List<ListBoxItem> Items(Window window) {
      return Pages(window).Items.Cast<ListBoxItem>().ToList();
    }

    private static string SelectedPage(Window window) {
      return (string)((ListBoxItem)Pages(window).SelectedItem).Content;
    }

    private static void Choose(Window window, string page) {
      Items(window).Single(i => (string)i.Content == page).IsSelected = true;
      WpfAppHost.Pump();
    }

    private static string[] VisibleHeadings(Window window) {
      return WpfAppHost.VisualDescendants<Label>(window).Where(l => l.IsVisible).Select(l => l.Content as string).ToArray();
    }

    private static string Hex(object brush) {
      return Assert.IsType<SolidColorBrush>(brush).Color.ToString();
    }

    [Fact]
    public void The_list_has_the_four_pages_in_order_with_names_for_screen_readers() {
      using (TempDb db = new TempDb()) {
        WithSettings(window => {
          ListBox list = Pages(window);
          Assert.Equal(PageNames, Items(window).Select(i => (string)i.Content).ToArray());
          Assert.Equal("Settings pages", AutomationProperties.GetName(list));
          Assert.All(Items(window), i => Assert.Equal((string)i.Content, AutomationProperties.GetName(i)));
          Assert.Equal(SelectionMode.Single, list.SelectionMode);
          Assert.Equal(140, Named<FrameworkElement>(window, "BorderSettingsPages").ActualWidth, 1);
          Assert.Equal(720, window.Width);
        });
      }
    }

    [Fact]
    public void Each_page_shows_only_its_own_sections_with_the_heading_style() {
      using (TempDb db = new TempDb()) {
        WithSettings(window => {
          foreach (string page in PageNames) {
            Choose(window, page);
            Assert.Equal(PageHeadings[page], VisibleHeadings(window));
            Assert.All(WpfAppHost.VisualDescendants<Label>(window).Where(l => l.IsVisible),
              l => Assert.Equal(window.FindResource("StyleSettingsCategory"), l.Style));
          }
          Choose(window, "Appearance");
          Assert.True(Named<RadioButton>(window, "RadioThemeDark").IsVisible);
          Assert.False(Named<CheckBox>(window, "CheckSingleClickToOpen").IsVisible);
          Assert.False(Named<Button>(window, "ButtonShortcutBox").IsVisible);
          Assert.False(Named<CheckBox>(window, "CheckRememberScreenSetups").IsVisible);
          // General holds what the Keyboard and Screens pages had.
          Choose(window, "General");
          Assert.True(Named<CheckBox>(window, "CheckRememberScreenSetups").IsVisible);
          Assert.True(Named<TextBlock>(window, "InfoScreenSetups").IsVisible);
          Assert.True(Named<Button>(window, "ButtonShortcutBox").IsVisible);
          Assert.False(Named<RadioButton>(window, "RadioThemeDark").IsVisible);
          foreach (string gone in new[] { "PageKeyboard", "PageScreens", "PageItemKeyboard", "PageItemScreens" }) {
            Assert.Null(window.FindName(gone));
          }
        });
      }
    }

    [Fact]
    public void The_height_stays_the_same_on_every_page_and_every_page_fits_without_scrolling() {
      using (TempDb db = new TempDb()) {
        WithSettings(window => {
          FrameworkElement body = Named<FrameworkElement>(window, "PanelBody");
          // No page scrolls (a text box's own scroll viewer doesn't count).
          Assert.Empty(WpfAppHost.VisualDescendants<ScrollViewer>(body).Where(v => !(v.TemplatedParent is System.Windows.Controls.Primitives.TextBoxBase)));
          double height = window.ActualHeight;
          foreach (string page in PageNames) {
            Choose(window, page);
            Assert.Equal(height, window.ActualHeight, 0.5);
            FrameworkElement panel = Named<FrameworkElement>(window, "Page" + page);
            Assert.True(panel.IsVisible, page);
            panel.Measure(new Size(panel.ActualWidth, double.PositiveInfinity));
            Assert.True(panel.DesiredSize.Height <= body.ActualHeight + 0.5, page + " is taller than the body.");
            Point bottom = panel.TranslatePoint(new Point(0, panel.ActualHeight), body);
            Assert.True(bottom.Y <= body.ActualHeight + 0.5, page + " is clipped.");
          }
        });
      }
    }

    [Fact]
    public void Settings_opens_on_General_the_first_time_and_then_on_the_page_used_last() {
      using (TempDb db = new TempDb()) {
        WithSettings(window => {
          Assert.Equal("General", SelectedPage(window));
          Assert.Equal(PageHeadings["General"], VisibleHeadings(window));
          Choose(window, "Backups");
        });
        Assert.Equal("Backups", DataStore.AppSettings.Get(SettingsWindow.PageSettingKey));
        WithSettings(window => {
          Assert.Equal("Backups", SelectedPage(window));
          Assert.Equal(PageHeadings["Backups"], VisibleHeadings(window));
        });
      }
    }

    [Fact]
    public void An_unknown_saved_page_opens_General() {
      using (TempDb db = new TempDb()) {
        DataStore.AppSettings.Set(SettingsWindow.PageSettingKey, "Nowhere");
        WithSettings(window => Assert.Equal("General", SelectedPage(window)));
      }
    }

    [Theory]
    [InlineData("Keyboard")]
    [InlineData("Screens")]
    public void The_old_Keyboard_and_Screens_pages_open_General(string old) {
      using (TempDb db = new TempDb()) {
        // Saved by an older MDSHO.
        DataStore.AppSettings.Set(SettingsWindow.PageSettingKey, old);
        WithSettings(window => {
          Assert.Equal("General", SelectedPage(window));
          Choose(window, "Sync");
          window.ShowPage(old);
          WpfAppHost.Pump();
          Assert.Equal("General", SelectedPage(window));
        });
      }
    }

    [Fact]
    public void There_is_no_Apply_and_the_footer_keeps_its_height_on_every_page() {
      using (TempDb db = new TempDb()) {
        WithSettings(window => {
          Assert.Null(window.FindName("ButtonApply"));
          FrameworkElement footer = Named<FrameworkElement>(window, "Footer");
          foreach (string page in PageNames) {
            Choose(window, page);
            Assert.True(footer.IsVisible);
            Assert.Equal(78, footer.ActualHeight, 0.5);
          }
        });
      }
    }

    [Fact]
    public void Every_page_puts_a_label_above_each_control_and_descriptions_in_the_info_tooltips() {
      using (TempDb db = new TempDb()) {
        WithSettings(window => {
          // No grey description lines anywhere: every (i) has its text in the tooltip.
          foreach (string info in new[] { "InfoTextHistory", "InfoShortcut", "InfoScreenSetups", "InfoBackupFolder" }) {
            TextBlock icon = Named<TextBlock>(window, info);
            Assert.Equal("\ue92b", icon.Text);
            Assert.False(string.IsNullOrWhiteSpace(Assert.IsType<TextBlock>(icon.ToolTip).Text), info);
          }
          foreach (string gone in new[] { "TextWindowThemeHint", "TextTextHistoryHint", "TextShortcutHint", "TextScreenSetupsHint", "TextBackupOnHint",
              "TextBackupFolderHint", "TextBackupRestoreHint", "TextBackupError",
              // Fewer (i): these said no more than their label.
              "InfoIcons", "InfoWindowTheme", "InfoSingleClickToOpen", "InfoShowVersionInTitle", "InfoBackupOn", "InfoBackupKeep",
              "InfoYourData", "TextYourDataLabel", "InfoSyncOn" }) {
            Assert.Null(window.FindName(gone));
          }
          foreach ((string page, string label, string control) in new[] { ("Appearance", "TextIconsLabel", "PanelIconsAppearance"),
              ("Appearance", "TextWindowThemeLabel", "PanelWindowTheme"), ("General", "TextPanelsLabel", "CheckSingleClickToOpen"),
              ("General", "TextScreensLabel", "CheckRememberScreenSetups"), ("General", "TextTextHistoryLabel", "ComboTextHistoryKeep"),
              ("General", "TextShortcutLabel", "ButtonShortcutBox"), ("Backups", "TextBackupFolderLabel", "TextBackupFolder"),
              ("Backups", "TextBackupKeepLabel", "ComboBackupKeep") }) {
            Choose(window, page);
            FrameworkElement l = Named<FrameworkElement>(window, label), c = Named<FrameworkElement>(window, control);
            Point lp = l.TranslatePoint(new Point(0, l.ActualHeight), window), cp = c.TranslatePoint(new Point(0, 0), window);
            Assert.True(lp.Y <= cp.Y + 0.5, label + " is above " + control);
            Assert.Equal(lp.X, cp.X, 1);
          }
        });
      }
    }

    [Fact]
    public void The_list_uses_the_theme_brushes_in_Light_and_Dark() {
      using (TempDb db = new TempDb()) {
        WithSettings(window => {
          foreach (WindowThemeKind kind in new[] { WindowThemeKind.Light, WindowThemeKind.Dark }) {
            WindowThemes.Apply(kind);
            WpfAppHost.Pump();
            ResourceDictionary d = WindowThemes.ActiveDictionary;
            ListBoxItem selected = (ListBoxItem)Pages(window).ItemContainerGenerator.ContainerFromItem(Pages(window).SelectedItem);
            Border itemBorder = Assert.IsType<Border>(selected.Template.FindName("ItemBorder", selected));
            Border bar = Assert.IsType<Border>(selected.Template.FindName("SelectionBar", selected));
            Assert.Equal(Hex(d["Theme.ItemSelected"]), Hex(itemBorder.Background));
            Assert.Equal(Hex(d["Theme.Accent"]), Hex(bar.Background));
            Assert.Equal(3, bar.ActualWidth, 0.5);
            Assert.True(bar.IsVisible);
            ListBoxItem other = Items(window).First(i => !i.IsSelected);
            Assert.False(((Border)other.Template.FindName("SelectionBar", other)).IsVisible);
            Border separator = Named<Border>(window, "BorderSettingsPages");
            Assert.Equal(Hex(d["Theme.BarBackground"]), Hex(separator.BorderBrush));
            Assert.Equal(Hex(d["Theme.Text"]), Hex(selected.Foreground));
          }
          // Hover uses Theme.ItemHover (a DynamicResource, so it follows the theme).
          ListBoxItem item = Items(window)[0];
          Setter hover = item.Template.Triggers.OfType<Trigger>()
            .Where(t => t.Property == UIElement.IsMouseOverProperty)
            .SelectMany(t => t.Setters.OfType<Setter>())
            .Single(s => s.Property == Border.BackgroundProperty);
          Assert.Equal("Theme.ItemHover", Assert.IsType<DynamicResourceExtension>(hover.Value).ResourceKey);
        });
      }
    }

    [Fact]
    public void Down_and_Up_move_through_the_list_and_Tab_goes_into_the_page() {
      using (TempDb db = new TempDb()) {
        WpfAppHost.Run(() => {
          SettingsWindow window = Open();
          try {
            ListBox list = Pages(window);
            Assert.Equal(KeyboardNavigationMode.Once, KeyboardNavigation.GetTabNavigation(list));
            ListBoxItem first = Items(window)[0];
            Assert.True(first.Focus());
            WpfAppHost.Pump();
            Press(first, Key.Down);
            Assert.Equal("Appearance", SelectedPage(window));
            Press((UIElement)Keyboard.FocusedElement, Key.Down);
            Assert.Equal("Backups", SelectedPage(window));
            Press((UIElement)Keyboard.FocusedElement, Key.Up);
            Assert.Equal("Appearance", SelectedPage(window));
            Press((UIElement)Keyboard.FocusedElement, Key.Up);
            Assert.Equal("General", SelectedPage(window));
            // Tab leaves the list for the first control of the shown page.
            ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            WpfAppHost.Pump();
            Assert.Same(Named<CheckBox>(window, "CheckSingleClickToOpen"), Keyboard.FocusedElement);
          } finally {
            window.Close();
            WpfAppHost.Pump();
          }
        });
      }
    }

    private static void Press(UIElement target, Key key) {
      KeyEventArgs args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
      target.RaiseEvent(args);
      WpfAppHost.Pump();
    }
  }
}
