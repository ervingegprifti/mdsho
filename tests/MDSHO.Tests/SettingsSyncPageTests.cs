using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.0.0, Settings > Sync: keep this PC in sync, the folder, this PC's name, the status line with Sync now and the
  /// table of the other PCs. On, folder and name are saved on Apply; turning on makes a backup first.
  /// </summary>
  public class SettingsSyncPageTests {

    private sealed class Setup : IDisposable {
      public readonly TempDb Db = new TempDb();
      public readonly FakeAppServices Services = new FakeAppServices();
      public readonly FakeClock Clock = new FakeClock();
      public readonly string Profile;
      public readonly string SyncFolder;
      public readonly BackupService Backups;
      public readonly SyncService Sync;
      private readonly Func<string, string> originalPicker = SettingsWindow.PickSyncFolder;

      public Setup() {
        Profile = Path.Combine(Db.Folder, "Profile");
        Directory.CreateDirectory(Profile);
        SyncFolder = Path.Combine(Db.Folder, "Drive", "MDSHO Sync");
        Directory.CreateDirectory(SyncFolder);
        Backups = new BackupService(Clock, "HOMEPC", Profile, "2.0.0", new ScreenSetupTests.FakeTimer(), a => a());
        Services.Services.Backups = Backups;
        Sync = new SyncService(Clock, "2.0.0", new ScreenSetupTests.FakeTimer(), a => a(), Backups, () => new HashSet<long>(), r => { });
        Services.Services.Sync = Sync;
        SettingsWindow.PickSyncFolder = start => throw new InvalidOperationException("The folder picker was opened in a test.");
      }

      public void Dispose() {
        SettingsWindow.PickSyncFolder = originalPicker;
        Services.Dispose();
        Db.Dispose();
      }
    }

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
      ((ListBox)settings.FindName("ListSettingsPages")).Items.Cast<ListBoxItem>().Single(i => (string)i.Content == "Sync").IsSelected = true;
      WpfAppHost.Pump();
      return settings;
    }

    // Most tests here use Folder; a new PC starts on OneDrive (see SettingsSyncCloudTests).
    private static void WithSettings(Action<SettingsWindow> check, bool folder = true) {
      WpfAppHost.Run(() => {
        SettingsWindow settings = Open();
        if (folder) {
          ComboBox kind = (ComboBox)settings.FindName("ComboSyncKind");
          kind.SelectedItem = kind.Items.Cast<ComboBoxItem>().Single(i => (string)i.Tag == SyncKinds.Folder);
          WpfAppHost.Pump();
        }
        try {
          check(settings);
        } finally {
          if (settings.IsVisible) {
            settings.Close();
          }
          WindowThemes.Apply(WindowThemeKind.Light);
          WpfAppHost.Pump();
        }
      });
    }

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    // The tooltip text of an (i) icon.
    private static string Tip(SettingsWindow window, string info) {
      return Assert.IsType<TextBlock>(Named<TextBlock>(window, info).ToolTip).Text;
    }

    // Where an element sits on the page.
    private static Rect Place(SettingsWindow window, string name) {
      FrameworkElement e = Named<FrameworkElement>(window, name);
      return e.TransformToAncestor(Named<StackPanel>(window, "PageSync")).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
    }

    [Fact]
    public void Every_description_is_the_tooltip_of_an_info_icon_and_no_grey_lines_show() {
      using (Setup s = new Setup()) {
        WithSettings(window => {
          foreach (string info in new[] { "InfoSyncOn", "InfoSyncKind", "InfoSyncPlace", "InfoDeviceName", "InfoSyncPeers" }) {
            TextBlock icon = Named<TextBlock>(window, info);
            Assert.True(icon.IsVisible, info);
            Assert.Equal("\ue92b", icon.Text); // info_o in MDSHOFont
            Assert.False(string.IsNullOrWhiteSpace(Tip(window, info)), info);
            Assert.True(ToolTipService.GetShowOnDisabled(icon), info);
          }
          Assert.Null(window.FindName("TextSyncOnHint"));
          Assert.Null(window.FindName("TextSyncFolderHint"));
          Assert.Null(window.FindName("TextDeviceNameHint"));
        }, folder: false);
      }
    }

    [Fact]
    public void Each_label_sits_above_its_control_and_Sync_now_comes_last() {
      using (Setup s = new Setup()) {
        WithSettings(window => {
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          WpfAppHost.Pump();
          foreach ((string label, string control) in new[] { ("TextSyncKindLabel", "ComboSyncKind"), ("TextSyncPlaceLabel", "GridSyncAccount"),
              ("TextDeviceNameLabel", "TextDeviceName"), ("TextSyncPeersLabel", "BorderSyncPeers") }) {
            Rect l = Place(window, label), c = Place(window, control);
            Assert.True(l.Bottom <= c.Top, label + " is above " + control);
            Assert.Equal(l.Left, c.Left, 1);
          }
          Assert.True(Place(window, "ButtonSyncNow").Top > Place(window, "BorderSyncPeers").Bottom);
          Assert.True(Place(window, "TextSyncStatus").Top > Place(window, "BorderSyncPeers").Bottom);
        }, folder: false);
      }
    }

    [Fact]
    public void Everything_under_the_check_box_is_grey_while_it_is_clear() {
      using (Setup s = new Setup()) {
        WithSettings(window => {
          CheckBox on = Named<CheckBox>(window, "CheckSyncOn");
          StackPanel details = Named<StackPanel>(window, "PanelSyncDetails");
          Assert.False(details.IsEnabled);
          Assert.True(details.Opacity < 1);
          Assert.False(Named<ComboBox>(window, "ComboSyncKind").IsEnabled);
          Assert.False(Named<TextBox>(window, "TextDeviceName").IsEnabled);
          on.IsChecked = true;
          WpfAppHost.Pump();
          Assert.True(details.IsEnabled);
          Assert.Equal(1, details.Opacity);
          Assert.True(Named<ComboBox>(window, "ComboSyncKind").IsEnabled);
        }, folder: false);
      }
    }

    private static void Click(SettingsWindow window, string button) {
      Named<Button>(window, button).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
      WpfAppHost.Pump();
    }

    [Fact]
    public void The_page_comes_after_Backups_and_shows_sync_off() {
      using (Setup s = new Setup()) {
        WithSettings(window => {
          ListBox pages = Named<ListBox>(window, "ListSettingsPages");
          Assert.Equal(new[] { "Backups", "Sync" }, pages.Items.Cast<ListBoxItem>().Select(i => (string)i.Content).Skip(4).ToArray());
          Assert.True(Named<StackPanel>(window, "PageSync").IsVisible);
          CheckBox on = Named<CheckBox>(window, "CheckSyncOn");
          Assert.Equal("Keep this PC in sync with my other PCs", on.Content);
          Assert.False(on.IsChecked);
          Assert.Equal("Panels, groups, buttons, notes, comments and snippets, with their text and colours. Window places and this PC's settings stay here.",
            Tip(window, "InfoSyncOn"));
          TextBox folder = Named<TextBox>(window, "TextSyncFolder");
          Assert.True(folder.IsReadOnly);
          Assert.Equal("", folder.Text);
          Assert.Equal("...", Named<Button>(window, "ButtonSyncFolderChange").Content);
          Assert.Equal("Open", Named<Button>(window, "ButtonSyncFolderOpen").Content);
          Assert.Contains("Google Drive or OneDrive for desktop, Dropbox", Tip(window, "InfoSyncPlace"));
          Assert.Contains("same one on each PC", Tip(window, "InfoSyncPlace"));
          Assert.Equal(DeviceIdentity.Name, Named<TextBox>(window, "TextDeviceName").Text);
          Assert.Equal("Shown on your other PCs and in Text history.", Tip(window, "InfoDeviceName"));
          Assert.Equal("Sync is off.", Named<TextBlock>(window, "TextSyncStatus").Text);
          Assert.Equal("Sync now", Named<Button>(window, "ButtonSyncNow").Content);
          Assert.False(Named<Button>(window, "ButtonSyncNow").IsEnabled);
          Assert.False(Named<TextBlock>(window, "TextSyncBackupNotice").IsVisible);
        });
      }
    }

    [Fact]
    public void Apply_with_a_folder_turns_sync_on_after_a_backup_and_says_so_once() {
      using (Setup s = new Setup()) {
        SettingsWindow.PickSyncFolder = start => s.SyncFolder;
        WithSettings(window => {
          Click(window, "ButtonSyncFolderChange");
          Assert.Equal(s.SyncFolder, Named<TextBox>(window, "TextSyncFolder").Text);
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          Assert.False(SyncSettings.IsOn); // nothing saved before Apply
          Click(window, "ButtonApply");
          Assert.False(window.IsVisible);
        });
        Assert.True(SyncSettings.IsOn);
        Assert.Equal(s.SyncFolder, SyncSettings.Folder);
        Assert.Single(Directory.GetFiles(s.Backups.Folder, "MDSHO-backup-HOMEPC-before-sync-*.zip"));
        Assert.True(File.Exists(Path.Combine(s.SyncFolder, DeviceIdentity.Id, "index.json")));
        WithSettings(window => {
          TextBlock notice = Named<TextBlock>(window, "TextSyncBackupNotice");
          Assert.True(notice.IsVisible);
          Assert.Contains("Import data restores it", notice.Text);
          Assert.True(Named<CheckBox>(window, "CheckSyncOn").IsChecked);
          Assert.StartsWith("Up to date.", Named<TextBlock>(window, "TextSyncStatus").Text);
          Assert.True(Named<Button>(window, "ButtonSyncNow").IsEnabled);
        });
        WithSettings(window => Assert.False(Named<TextBlock>(window, "TextSyncBackupNotice").IsVisible));
      }
    }

    [Fact]
    public void Ticking_the_box_without_a_folder_asks_for_one() {
      using (Setup s = new Setup()) {
        SettingsWindow.PickSyncFolder = start => null;
        WithSettings(window => {
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          Click(window, "ButtonApply");
          Assert.True(window.IsVisible);
          Assert.True(Named<TextBlock>(window, "TextSyncError").IsVisible);
        });
        Assert.False(SyncSettings.IsOn);
      }
    }

    [Fact]
    public void Clearing_the_box_turns_sync_off_and_keeps_the_folder() {
      using (Setup s = new Setup()) {
        s.Sync.TurnOn(s.SyncFolder);
        WithSettings(window => {
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = false;
          Click(window, "ButtonApply");
        });
        Assert.False(SyncSettings.IsOn);
        Assert.Equal(s.SyncFolder, SyncSettings.Folder);
        Assert.True(Directory.Exists(Path.Combine(s.SyncFolder, DeviceIdentity.Id)));
      }
    }

    [Fact]
    public void Apply_saves_this_PCs_name() {
      using (Setup s = new Setup()) {
        WithSettings(window => {
          Named<TextBox>(window, "TextDeviceName").Text = "  Home PC ";
          Click(window, "ButtonApply");
        });
        Assert.Equal("Home PC", DeviceIdentity.Name);
      }
    }

    [Fact]
    public void Closing_without_Apply_saves_nothing() {
      using (Setup s = new Setup()) {
        SettingsWindow.PickSyncFolder = start => s.SyncFolder;
        WithSettings(window => {
          Click(window, "ButtonSyncFolderChange");
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          Named<TextBox>(window, "TextDeviceName").Text = "Other name";
        });
        Assert.False(SyncSettings.IsOn);
        Assert.Equal("", SyncSettings.Folder);
        Assert.NotEqual("Other name", DeviceIdentity.Name);
      }
    }

    [Fact]
    public void Sync_now_runs_a_round_and_the_table_lists_the_other_PCs() {
      using (Setup s = new Setup()) {
        string device = Guid.NewGuid().ToString();
        MDSHO.Data.SyncFolder.WriteIndex(MDSHO.Data.SyncFolder.DeviceFolder(s.SyncFolder, device),
          new SyncIndex { Device = device, Name = "Work PC", AppVersion = "2.0.0", Seq = 1, WrittenAt = s.Clock.GetUtcNow().ToUnixTimeMilliseconds() });
        SyncSettings.Save(true, s.SyncFolder);
        WithSettings(window => {
          Click(window, "ButtonSyncNow");
          Assert.Equal("Up to date. Last sync just now.", Named<TextBlock>(window, "TextSyncStatus").Text);
          ItemsControl peers = Named<ItemsControl>(window, "ListSyncPeers");
          SyncPeerRow row = Assert.IsType<SyncPeerRow>(peers.Items.Cast<object>().Single());
          Assert.Equal(("Work PC", "Today 09:12", "2.0.0"), (row.Name, row.LastSync, row.Version));
        });
      }
    }

    // ---- Pictures for review (only when asked for) ----

    /// <summary>
    /// Saves PNGs of the Sync page in three states. Does nothing unless MDSHO_SCREENSHOT_DIR names an existing folder.
    /// </summary>
    [Fact]
    public void Render_pictures_when_asked() {
      string folder = Environment.GetEnvironmentVariable("MDSHO_SCREENSHOT_DIR");
      if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { return; }
      using (Setup s = new Setup()) {
        object oldFont = null;
        WpfAppHost.Run(() => {
          oldFont = System.Windows.Application.Current.Resources["IconFont"];
          System.Windows.Application.Current.Resources["IconFont"] = new System.Windows.Media.FontFamily(new Uri("pack://application:,,,/MDSHO;component/"), "./Assets/Fonts/#MDSHOFont");
        });
        WithSettings(window => {
          try {
            ComboBox kind = Named<ComboBox>(window, "ComboSyncKind");
            CheckBox on = Named<CheckBox>(window, "CheckSyncOn");
            ItemsControl peers = Named<ItemsControl>(window, "ListSyncPeers");
            TextBlock onInfo = ((StackPanel)on.Parent).Children.OfType<TextBlock>().Single();
            kind.SelectedIndex = 0;
            WpfAppHost.Pump();
            SavePicture(window, onInfo, Path.Combine(folder, "sync-1-off.png"));
            on.IsChecked = true;
            WpfAppHost.Pump();
            SavePicture(window, Named<TextBlock>(window, "InfoSyncPlace"), Path.Combine(folder, "sync-2-onedrive.png"));
            kind.SelectedIndex = 2;
            Named<TextBox>(window, "TextSyncFolder").Text = @"M:\My Drive\mdsho-sync";
            peers.ItemsSource = new[] { new SyncPeerRow { Name = "OFFICE-PC", LastSync = "Today 18:40", Version = "2.1.0" } };
            WpfAppHost.Pump();
            SavePicture(window, Named<TextBlock>(window, "InfoSyncPlace"), Path.Combine(folder, "sync-3-folder.png"));
          } finally {
            System.Windows.Application.Current.Resources["IconFont"] = oldFont;
          }
        });
      }
    }

    // The window with the tooltip of one (i) drawn under it, as it shows on hover.
    private static void SavePicture(Window window, FrameworkElement info, string path) {
      FrameworkElement root = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(window, 0);
      root.UpdateLayout();
      TextBlock text = (TextBlock)info.ToolTip;
      ToolTip tip = new ToolTip { Content = new TextBlock { MaxWidth = 300, TextWrapping = TextWrapping.Wrap, Text = text.Text }, PlacementTarget = info, Placement = PlacementMode.Bottom, IsOpen = true };
      WpfAppHost.Pump();
      tip.UpdateLayout();
      Point at = info.TranslatePoint(new Point(0, info.ActualHeight + 2), root);
      int width = (int)Math.Ceiling(root.ActualWidth), height = (int)Math.Ceiling(root.ActualHeight);
      System.Windows.Media.Imaging.RenderTargetBitmap bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
      System.Windows.Media.DrawingVisual visual = new System.Windows.Media.DrawingVisual();
      using (System.Windows.Media.DrawingContext dc = visual.RenderOpen()) {
        dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new Rect(0, 0, width, height));
        dc.DrawRectangle(new System.Windows.Media.VisualBrush(root), null, new Rect(0, 0, width, height));
        dc.DrawRectangle(new System.Windows.Media.VisualBrush(tip), null, new Rect(at.X, at.Y, tip.ActualWidth, tip.ActualHeight));
      }
      bitmap.Render(visual);
      tip.IsOpen = false;
      System.Windows.Media.Imaging.PngBitmapEncoder encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
      encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
      using (FileStream fs = File.Create(path)) { encoder.Save(fs); }
    }
  }
}
