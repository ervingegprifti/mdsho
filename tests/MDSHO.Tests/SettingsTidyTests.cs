using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The Settings layout: one filled button style on the pages, a "..." folder button, a slim Apply bar, even spacing,
  /// page titles that line up with the list, short hints under their own control, and a height that never changes.
  /// </summary>
  public class SettingsTidyTests {

    private static readonly string[] PageButtons = { "ButtonBackupFolderChange", "ButtonBackupFolderOpen", "ButtonBackUpNow", "ButtonShortcutDefault", "ButtonShortcutOff" };
    private static readonly string[] Pages = { "General", "Appearance", "Backups" };

    private sealed class Setup : IDisposable {
      public readonly TempDb Db = new TempDb();
      public readonly FakeAppServices Services = new FakeAppServices();
      public readonly BackupService Backups;

      public Setup() {
        string profile = Path.Combine(Db.Folder, "Profile");
        Backups = new BackupService(new FakeClock(), "HOMEPC", profile, "1.12.2", new ScreenSetupTests.FakeTimer(), a => a());
        Services.Services.Backups = Backups;
      }

      public void Dispose() {
        Services.Dispose();
        Db.Dispose();
      }
    }

    private static SettingsWindow Open(string page = "Backups") {
      PanelViewModel w = new AppViewModel().AddPanel("TEST", 100, 100);
      SettingsWindow settings = new SettingsWindow(w) {
        WindowStartupLocation = WindowStartupLocation.Manual,
        Left = -10000,
        Top = -10000,
        ShowActivated = false,
        ShowInTaskbar = false
      };
      settings.Show();
      WpfAppHost.Pump();
      Choose(settings, page);
      return settings;
    }

    private static void Choose(Window window, string page) {
      ((ListBox)window.FindName("ListSettingsPages")).Items.Cast<ListBoxItem>().Single(i => (string)i.Content == page).IsSelected = true;
      WpfAppHost.Pump();
    }

    private static void WithSettings(Action<SettingsWindow> check, string page = "Backups") {
      WpfAppHost.Run(() => {
        SettingsWindow settings = Open(page);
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

    private static string Hex(object brush) {
      return Assert.IsType<SolidColorBrush>(brush).Color.ToString();
    }

    private static Point TopLeft(FrameworkElement element, Visual relativeTo) {
      return element.TranslatePoint(new Point(0, 0), (UIElement)relativeTo);
    }

    [Fact]
    public void The_page_buttons_are_all_quiet_and_26_px_high() {
      using (new Setup()) {
        WithSettings(window => {
          Style style = Assert.IsType<Style>(window.FindResource("StyleQuietButton"));
          foreach (WindowThemeKind kind in new[] { WindowThemeKind.Light, WindowThemeKind.Dark }) {
            WindowThemes.Apply(kind);
            WpfAppHost.Pump();
            foreach (string name in PageButtons) {
              Button button = Named<Button>(window, name);
              Assert.Same(style, button.Style);
              Assert.Equal(DependencyProperty.UnsetValue, button.ReadLocalValue(Control.BackgroundProperty));
              Assert.Equal(Hex(WindowThemes.ActiveDictionary["Theme.QuietButton"]), Hex(button.Background));
              // At least 26 px from the style, not a fixed height (2.3.1: the text needs the room); shown ones stay 26 below.
              Assert.Equal((26.0, true), (button.MinHeight, double.IsNaN(button.Height)));
            }
          }
          Choose(window, "Backups");
          foreach (string name in new[] { "ButtonBackupFolderChange", "ButtonBackupFolderOpen", "ButtonBackUpNow", "ButtonRestore", "ButtonExport" }) {
            Assert.Equal(26, Named<Button>(window, name).ActualHeight, 0.5);
          }
        });
      }
    }

    [Fact]
    public void A_disabled_button_is_pale_so_it_does_not_look_clickable() {
      using (new Setup()) {
        WithSettings(window => {
          Button button = Named<Button>(window, "ButtonBackUpNow");
          Assert.Equal(1, button.Opacity);
          button.IsEnabled = false;
          WpfAppHost.Pump();
          Assert.InRange(button.Opacity, 0.2, 0.5);
          // Every button, also those outside Settings.
          Button other = new Button { Style = (Style)window.FindResource("StyleStrongButton"), IsEnabled = false };
          Assert.InRange(other.Opacity, 0.2, 0.5);
          Assert.NotEqual(System.Windows.Input.Cursors.Hand, button.Cursor);
          button.IsEnabled = true;
          WpfAppHost.Pump();
          Assert.Equal(1, button.Opacity);
          Assert.Equal(System.Windows.Input.Cursors.Hand, button.Cursor);
        });
      }
    }

    [Fact]
    public void Hover_and_press_change_the_page_buttons_colour() {
      using (new Setup()) {
        WithSettings(window => {
          ControlTemplate template = Named<Button>(window, "ButtonBackUpNow").Template;
          Assert.Contains(template.Triggers.OfType<Trigger>(), t => t.Property == UIElement.IsMouseOverProperty);
          Assert.Contains(template.Triggers.OfType<Trigger>(), t => t.Property == System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty);
        });
      }
    }

    [Fact]
    public void No_beige_secondary_buttons_are_left() {
      string xaml = File.ReadAllText(Path.Combine(ThirdPartyNoticesTests.RepoRoot(), "src", "MDSHO.App", "SettingsWindow.xaml"));
      Assert.DoesNotContain("Theme.SecondaryButton", xaml);
    }

    [Fact]
    public void Change_is_a_small_square_dots_button_named_Change_folder() {
      using (new Setup()) {
        WithSettings(window => {
          Button change = Named<Button>(window, "ButtonBackupFolderChange");
          Assert.Equal("...", change.Content);
          Assert.Equal("Change folder", change.ToolTip);
          Assert.Equal("Change folder", AutomationProperties.GetName(change));
          Assert.Equal(32, change.ActualWidth, 0.5);
        });
      }
    }

    [Fact]
    public void The_footer_is_a_bar_like_Run_commands_with_the_message_top_left_and_no_Apply() {
      // The same markup: a Footer border on Theme.WindowBackground holding FooterContent, and no line above it.
      string root = ThirdPartyNoticesTests.RepoRoot();
      string settingsXaml = File.ReadAllText(Path.Combine(root, "src", "MDSHO.App", "SettingsWindow.xaml"));
      string runXaml = File.ReadAllText(Path.Combine(root, "src", "MDSHO.App", "RunCommandWindow.xaml"));
      System.Text.RegularExpressions.Regex footerTag = new System.Text.RegularExpressions.Regex("<Border x:Name=\"Footer\"[^>]*>");
      string settingsFooter = footerTag.Match(settingsXaml).Value;
      string runFooter = footerTag.Match(runXaml).Value;
      Assert.Contains("Background=\"{DynamicResource Theme.WindowBackground}\"", runFooter);
      Assert.Contains("Background=\"{DynamicResource Theme.WindowBackground}\"", settingsFooter);
      Assert.DoesNotContain("BorderThickness", settingsFooter);
      using (Setup s = new Setup()) {
        WithSettings(window => {
          foreach (WindowThemeKind kind in new[] { WindowThemeKind.Light, WindowThemeKind.Dark }) {
            WindowThemes.Apply(kind);
            WpfAppHost.Pump();
            Border footer = Named<Border>(window, "Footer");
            Assert.Equal(Hex(WindowThemes.ActiveDictionary["Theme.WindowBackground"]), Hex(footer.Background));
            Assert.Equal(new Thickness(0), footer.BorderThickness);
          }
          Assert.Null(window.FindName("ButtonApply"));
          Assert.Equal(new Thickness(26), Named<FrameworkElement>(window, "PanelBody").Margin);
          Assert.Equal(78, Named<Border>(window, "Footer").ActualHeight, 0.5);
          TextBlock message = Named<TextBlock>(window, "TextFooterMessage");
          Assert.Equal(VerticalAlignment.Top, message.VerticalAlignment);
          Assert.Equal(HorizontalAlignment.Stretch, message.HorizontalAlignment);
          Assert.Equal(TextWrapping.Wrap, message.TextWrapping);
        });
      }
    }

    [Fact]
    public void Pages_have_even_padding_and_titles_line_up_with_the_first_list_item() {
      using (new Setup()) {
        WithSettings(window => {
          FrameworkElement body = Named<FrameworkElement>(window, "PanelBody");
          double h = 26;
          Assert.Equal(new Thickness(h), body.Margin);
          // The list starts where the page does, so its first item lines up with the page title.
          Assert.Equal(h, ((ListBox)window.FindName("ListSettingsPages")).Padding.Top, 0.5);
          ListBoxItem first = ((ListBox)window.FindName("ListSettingsPages")).Items.Cast<ListBoxItem>().First();
          foreach (string page in Pages) {
            Choose(window, page);
            Label title = WpfAppHost.VisualDescendants<Label>(Named<FrameworkElement>(window, "Page" + page)).First();
            Assert.Equal(15, title.FontSize);
            Assert.Equal(FontWeights.SemiBold, title.FontWeight);
            Assert.Equal(Hex(WindowThemes.ActiveDictionary["Theme.TextStrong"]), Hex(title.Foreground));
            Assert.Equal(TopLeft(first, window).Y, TopLeft(title, window).Y, 1.0);
          }
        });
      }
    }

    [Fact]
    public void Labels_are_14_px_under_the_control_before_and_4_px_above_their_own() {
      using (new Setup()) {
        WithSettings(window => {
          double Top(string name) => TopLeft(Named<FrameworkElement>(window, name), window).Y;
          double Bottom(string name) => Top(name) + Named<FrameworkElement>(window, name).ActualHeight;
          FrameworkElement folderLabel = (FrameworkElement)Named<FrameworkElement>(window, "TextBackupFolderLabel").Parent;
          Choose(window, "Backups");
          Assert.Equal(new Thickness(0, 14, 0, 4), folderLabel.Margin);
          Assert.Equal(Hex(WindowThemes.ActiveDictionary["Theme.TextSecondary"]), Hex(Named<TextBlock>(window, "TextBackupFolderLabel").Foreground));
          Assert.Equal("Folder", Named<TextBlock>(window, "TextBackupFolderLabel").Text);
          Assert.Equal(Bottom("TextBackupFolder") + 14, TopLeft((FrameworkElement)Named<FrameworkElement>(window, "TextBackupKeepLabel").Parent, window).Y, 1.0);
        });
      }
    }

    [Fact]
    public void Backups_is_once_a_day_folder_keep_then_three_buttons_without_a_label() {
      using (new Setup()) {
        WithSettings(window => {
          Choose(window, "Backups");
          double Top(string name) => TopLeft(Named<FrameworkElement>(window, name), window).Y;
          Assert.True(Top("CheckBackupOn") < Top("TextBackupFolder"));
          Assert.True(Top("TextBackupFolder") < Top("ComboBackupKeep"));
          // The buttons come a little under the list, with no label between.
          double gap = Top("ButtonBackUpNow") - (Top("ComboBackupKeep") + Named<FrameworkElement>(window, "ComboBackupKeep").ActualHeight);
          Assert.InRange(gap, 10, 16);
          Assert.Null(window.FindName("TextYourDataLabel"));
          Assert.True(Top("ButtonBackUpNow") < Top("TextLastBackup"));
          Assert.Equal(Top("ButtonBackUpNow"), Top("ButtonRestore"), 0.5);
          Assert.Equal(Top("ButtonBackUpNow"), Top("ButtonExport"), 0.5);
          double left = TopLeft(Named<FrameworkElement>(window, "CheckBackupOn"), window).X;
          foreach (string name in new[] { "TextBackupFolder", "ComboBackupKeep", "ButtonBackUpNow", "TextLastBackup" }) {
            Assert.Equal(left, TopLeft(Named<FrameworkElement>(window, name), window).X, 1.0);
          }
          Assert.Equal("Backups to keep", AutomationProperties.GetName(Named<ComboBox>(window, "ComboBackupKeep")));
          Assert.Equal(Hex(WindowThemes.ActiveDictionary["Theme.Text"]), Hex(Named<TextBlock>(window, "TextLastBackup").Foreground));
          Assert.Null(window.FindName("TextBackupKeep"));
          Assert.Null(window.FindName("PanelBackupKeep"));
        });
      }
    }

    [Fact]
    public void A_backup_error_shows_in_the_footer_and_the_window_keeps_its_height() {
      double plain = 0;
      using (new Setup()) {
        WithSettings(window => plain = window.ActualHeight);
      }
      using (Setup s = new Setup()) {
        string blocker = Path.Combine(s.Db.Folder, "a rather long folder name for a test", "blocker.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(blocker));
        File.WriteAllText(blocker, "x");
        s.Backups.Save(true, Path.Combine(blocker, "mdsho-backups"), 10);
        s.Backups.RunIfDue();
        Assert.NotNull(s.Backups.LastErrorText);
        WithSettings(window => {
          Choose(window, "Backups");
          TextBlock error = Named<TextBlock>(window, "TextFooterMessage");
          Assert.True(error.IsVisible);
          Assert.Equal(s.Backups.LastErrorText, error.Text);
          Assert.Equal(Hex(WindowThemes.ActiveDictionary["Theme.HintErrorText"]), Hex(error.Foreground));
          // Three lines at most, with the full text in the tooltip.
          Assert.True(error.ActualHeight <= 49, "The message is " + error.ActualHeight + " px high.");
          Assert.Equal(error.Text, error.ToolTip);
          Assert.Equal(plain, window.ActualHeight, 0.5);
          // Each page shows its own message: none on Appearance.
          Choose(window, "Appearance");
          Assert.False(error.IsVisible);
          foreach (string page in Pages) {
            Choose(window, page);
            Assert.Equal(plain, window.ActualHeight, 0.5);
          }
        });
      }
    }

    [Fact]
    public void The_window_stays_compact() {
      // The Sync page is the tallest, with its status line and a table of two other PCs, inside 26 px margins and the
      // 78 px footer. This catches it growing further.
      using (new Setup()) {
        WithSettings(window => Assert.True(window.ActualHeight <= 565, "Settings is " + window.ActualHeight + " px high."));
      }
    }
  }
}
