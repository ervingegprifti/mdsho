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
          // The check box says it all, so it has no (i); the others keep theirs.
          Assert.Null(window.FindName("InfoSyncOn"));
          foreach (string info in new[] { "InfoSyncBackups", "InfoSyncKind", "InfoDeviceName", "InfoSyncPeers" }) {
            TextBlock icon = Named<TextBlock>(window, info);
            Assert.True(icon.IsVisible, info);
            Assert.Equal("\ue92b", icon.Text); // info_o in MDSHOFont
            Assert.False(string.IsNullOrWhiteSpace(Tip(window, info)), info);
            Assert.True(ToolTipService.GetShowOnDisabled(icon), info);
          }
          Assert.Null(window.FindName("TextSyncOnHint"));
          Assert.Null(window.FindName("TextSyncFolderHint"));
          Assert.Null(window.FindName("TextDeviceNameHint"));
          // One (i) for the whole Sync through line, for the cloud accounts and the folder.
          Assert.Null(window.FindName("InfoSyncPlace"));
          Assert.Null(window.FindName("TextSyncPlaceLabel"));
          Assert.Contains("same OneDrive or Google account", Tip(window, "InfoSyncKind"));
          Assert.Contains("same folder", Tip(window, "InfoSyncKind"));
        }, folder: false);
      }
    }

    [Fact]
    public void Each_label_sits_above_its_control_and_Sync_now_comes_last() {
      using (Setup s = new Setup()) {
        WithSettings(window => {
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          WpfAppHost.Pump();
          foreach ((string label, string control) in new[] { ("TextSyncKindLabel", "ComboSyncKind"),
              ("TextDeviceNameLabel", "TextDeviceName"), ("TextSyncPeersLabel", "BorderSyncPeers") }) {
            Rect l = Place(window, label), c = Place(window, control);
            Assert.True(l.Bottom <= c.Top, label + " is above " + control);
            Assert.Equal(l.Left, c.Left, 1);
          }
          // Sync through, the account box and its buttons on one line, the list narrow.
          Rect kind = Place(window, "ComboSyncKind");
          Assert.InRange(kind.Width, 100, 130);
          foreach (string name in new[] { "TextSyncAccount", "ButtonSyncConnect" }) {
            Rect r = Place(window, name);
            Assert.Equal(kind.Top + kind.Height / 2, r.Top + r.Height / 2, 1);
            Assert.True(r.Left > kind.Right, name + " is right of the list");
          }
          // Sync now last, on the left, its status right after it on the same line.
          Rect now = Place(window, "ButtonSyncNow"), status = Place(window, "TextSyncStatus");
          Assert.True(now.Top > Place(window, "BorderSyncPeers").Bottom);
          Assert.Equal(kind.Left, now.Left, 1);
          Assert.True(status.Left > now.Right && status.Left - now.Right < 20);
          Assert.Equal(now.Top + now.Height / 2, status.Top + status.Height / 2, 1);
          // Long messages go in the footer, not on the page.
          Assert.Null(window.FindName("PanelSyncMessage"));
          // Keep my backups here too, right under Keep this PC in sync; the name box as wide as the list.
          Rect on = Place(window, "CheckSyncOn"), backups = Place(window, "CheckSyncBackups");
          Assert.True(backups.Top >= on.Bottom && backups.Top - on.Bottom < 14);
          Assert.Equal(on.Left, backups.Left, 1);
          Assert.Equal(kind.Width, Place(window, "TextDeviceName").Width, 1);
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

    // Sync on through the test folder, with a round that does what the test says (on the UI thread, so it can pump).
    private static void UseRound(Setup s, Func<SyncOptions, SyncResult> round) {
      SyncSettings.Save(true, s.SyncFolder);
      s.Services.Services.Sync = new SyncService(s.Clock, "2.0.0", new ScreenSetupTests.FakeTimer(), a => a(), s.Backups,
        () => new HashSet<long>(), r => { }, null, round);
    }

    [Fact]
    public void A_big_round_shows_the_percent_beside_Sync_now_and_a_bar_with_the_files_under_it() {
      using (Setup s = new Setup()) {
        string status = null, files = null;
        double bar = -1;
        bool barShown = false;
        SettingsWindow page = null;
        UseRound(s, options => {
          options.Progress(1, 200);
          s.Clock.Now = s.Clock.Now.AddSeconds(50);
          options.Progress(84, 200);
          WpfAppHost.Pump();
          status = Named<TextBlock>(page, "TextSyncStatus").Text;
          files = Named<TextBlock>(page, "TextSyncProgress").Text;
          ProgressBar progress = Named<ProgressBar>(page, "ProgressSync");
          // On the page right under Sync now, as wide as the page, the file count under it; not in the footer.
          TextBlock count = Named<TextBlock>(page, "TextSyncProgress");
          Rect now = Place(page, "ButtonSyncNow"), barPlace = Place(page, "ProgressSync"), countPlace = Place(page, "TextSyncProgress");
          barShown = progress.IsVisible && count.IsVisible
            && !progress.IsDescendantOf(Named<FrameworkElement>(page, "Footer"))
            && Named<FrameworkElement>(page, "PageSync").IsAncestorOf(progress)
            && barPlace.Top > now.Bottom && barPlace.Top - now.Bottom <= 12
            && Math.Abs(barPlace.Left - now.Left) < 1 && Math.Abs(barPlace.Width - Named<FrameworkElement>(page, "PageSync").ActualWidth) < 1
            && barPlace.Height <= 6 && countPlace.Top >= barPlace.Bottom;
          bar = progress.Value;
          return new SyncResult { FolderReachable = true };
        });
        WithSettings(window => {
          page = window;
          Click(window, "ButtonSyncNow");
          WpfAppHost.Pump();
          Assert.Equal("Syncing 42%, about 1 minute left.", status);
          Assert.Equal("84 of 200 files", files);
          Assert.True(barShown);
          Assert.Equal(42, bar);
          // Done: the bar goes. The footer only ever holds long messages.
          Assert.False(Named<ProgressBar>(window, "ProgressSync").IsVisible);
          Assert.False(Named<TextBlock>(window, "TextSyncProgress").IsVisible);
          Assert.Equal(new[] { "TextFooterMessage" }, WpfAppHost.VisualDescendants<FrameworkElement>(Named<FrameworkElement>(window, "FooterContent"))
            .Select(e => e.Name).Where(n => n.Length > 0).ToArray());
        });
      }
    }

    [Fact]
    public void A_problem_shows_a_short_status_and_the_details_in_red_under_Sync_now() {
      using (Setup s = new Setup()) {
        UseRound(s, options => new SyncResult { FolderReachable = false });
        WithSettings(window => {
          Click(window, "ButtonSyncNow");
          WpfAppHost.Pump();
          Assert.StartsWith("Can't sync", Named<TextBlock>(window, "TextSyncStatus").Text);
          TextBlock hint = Named<TextBlock>(window, "TextFooterMessage");
          Assert.True(hint.IsVisible);
          Assert.StartsWith("The sync folder can't be reached", hint.Text);
          Assert.True(hint.IsDescendantOf(Named<FrameworkElement>(window, "Footer")));
          Assert.Equal(VerticalAlignment.Top, hint.VerticalAlignment);
          Assert.Equal(Hex(window.FindResource("Theme.HintErrorText")), Hex(hint.Foreground));
          Assert.Equal(TextWrapping.Wrap, hint.TextWrapping);
        });
      }
    }

    private static string Hex(object brush) => ((System.Windows.Media.SolidColorBrush)brush).Color.ToString();

    [Fact]
    public void A_small_round_moves_the_dots_after_Syncing() {
      Assert.Equal(new[] { "Syncing.", "Syncing..", "Syncing...", "Syncing." },
        Enumerable.Range(0, 4).Select(SettingsWindow.SyncingText).ToArray());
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
          Assert.Equal(new[] { "Backups", "Sync" }, pages.Items.Cast<ListBoxItem>().Select(i => (string)i.Content).Skip(2).ToArray());
          Assert.True(Named<StackPanel>(window, "PageSync").IsVisible);
          // The heading says what syncs: the shortcuts, not the PC.
          Assert.Equal("Sync shortcuts between PCs", WpfAppHost.VisualDescendants<Label>(Named<StackPanel>(window, "PageSync")).First().Content);
          CheckBox on = Named<CheckBox>(window, "CheckSyncOn");
          Assert.Equal("Keep this PC's shortcuts in sync with my other PCs", on.Content);
          Assert.False(on.IsChecked);
          TextBox folder = Named<TextBox>(window, "TextSyncFolder");
          Assert.True(folder.IsReadOnly);
          Assert.Equal("", folder.Text);
          Assert.Equal("...", Named<Button>(window, "ButtonSyncFolderChange").Content);
          Assert.Equal("Open", Named<Button>(window, "ButtonSyncFolderOpen").Content);
          Assert.Contains("Dropbox", Tip(window, "InfoSyncKind"));
          Assert.Equal(DeviceIdentity.Name, Named<TextBox>(window, "TextDeviceName").Text);
          Assert.StartsWith("Shown on your other PCs and in Text history.", Tip(window, "InfoDeviceName"));
          Assert.Equal("Sync is off.", Named<TextBlock>(window, "TextSyncStatus").Text);
          Assert.Equal("Sync now", Named<Button>(window, "ButtonSyncNow").Content);
          Assert.False(Named<Button>(window, "ButtonSyncNow").IsEnabled);
          Assert.False(Named<TextBlock>(window, "TextFooterMessage").IsVisible);
          // No Apply: every change acts at once.
          Assert.Null(window.FindName("ButtonApply"));
        });
      }
    }

    [Fact]
    public void A_folder_picked_with_the_box_cleared_is_kept_and_sync_stays_off() {
      using (Setup s = new Setup()) {
        SettingsWindow.PickSyncFolder = start => s.SyncFolder;
        WithSettings(window => {
          Click(window, "ButtonSyncFolderChange");
          Assert.False(SyncSettings.IsOn);
          Assert.Equal(s.SyncFolder, SyncSettings.Folder);
        });
        // Opened again, the folder is still there.
        WithSettings(window => Assert.Equal(s.SyncFolder, Named<TextBox>(window, "TextSyncFolder").Text));
      }
    }

    [Fact]
    public void Picking_a_folder_with_the_box_ticked_turns_sync_on_at_once_after_a_backup() {
      using (Setup s = new Setup()) {
        SettingsWindow.PickSyncFolder = start => s.SyncFolder;
        WithSettings(window => {
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          WpfAppHost.Pump();
          Assert.False(SyncSettings.IsOn);
          Assert.Equal("Pick the sync folder to start syncing.", Named<TextBlock>(window, "TextSyncStatus").Text);
          Click(window, "ButtonSyncFolderChange");
          Assert.True(window.IsVisible);
          Assert.True(SyncSettings.IsOn);
          Assert.Equal(s.SyncFolder, SyncSettings.Folder);
          Assert.StartsWith("Shortcuts synced ", Named<TextBlock>(window, "TextSyncStatus").Text);
          Assert.True(Named<Button>(window, "ButtonSyncNow").IsEnabled);
          // The backup notice shows once, in the footer.
          TextBlock footer = Named<TextBlock>(window, "TextFooterMessage");
          Assert.True(footer.IsVisible);
          Assert.Contains("Restore", footer.Text);
        });
        Assert.Single(Directory.GetFiles(s.Backups.Folder, "MDSHO-backup-HOMEPC-before-sync-*.zip"));
        Assert.True(File.Exists(Path.Combine(s.SyncFolder, DeviceIdentity.Id, "index.json")));
        WithSettings(window => Assert.False(Named<TextBlock>(window, "TextFooterMessage").IsVisible));
      }
    }

    [Fact]
    public void Ticking_the_box_without_a_folder_says_to_pick_one() {
      using (Setup s = new Setup()) {
        WithSettings(window => {
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          WpfAppHost.Pump();
          Assert.Equal("Pick the sync folder to start syncing.", Named<TextBlock>(window, "TextSyncStatus").Text);
          Assert.False(Named<Button>(window, "ButtonSyncNow").IsEnabled);
        });
        Assert.False(SyncSettings.IsOn);
      }
    }

    [Fact]
    public void Clearing_the_box_turns_sync_off_at_once_and_keeps_the_folder() {
      using (Setup s = new Setup()) {
        s.Sync.TurnOn(s.SyncFolder);
        WithSettings(window => {
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = false;
          WpfAppHost.Pump();
          Assert.False(SyncSettings.IsOn);
          Assert.Equal("Sync is off.", Named<TextBlock>(window, "TextSyncStatus").Text);
        });
        Assert.Equal(s.SyncFolder, SyncSettings.Folder);
        Assert.True(Directory.Exists(Path.Combine(s.SyncFolder, DeviceIdentity.Id)));
      }
    }

    [Fact]
    public void Keep_my_backups_here_too_shows_and_saves_the_backup_setting_at_once() {
      using (Setup s = new Setup()) {
        s.Backups.KeepInSyncPlace = true;
        WithSettings(window => {
          CheckBox keep = Named<CheckBox>(window, "CheckSyncBackups");
          Assert.Equal("Keep my backups here too", keep.Content);
          Assert.True(keep.IsChecked);
          keep.IsChecked = false;
          WpfAppHost.Pump();
          Assert.False(s.Backups.KeepInSyncPlace);
          keep.IsChecked = true;
          WpfAppHost.Pump();
          Assert.True(s.Backups.KeepInSyncPlace);
        });
      }
    }

    [Fact]
    public void This_PCs_name_is_saved_on_Enter_and_when_Settings_closes() {
      using (Setup s = new Setup()) {
        WithSettings(window => {
          TextBox name = Named<TextBox>(window, "TextDeviceName");
          name.Text = "  Home PC ";
          name.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(name), 0, System.Windows.Input.Key.Enter) {
            RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent
          });
          Assert.Equal("Home PC", DeviceIdentity.Name);
          name.Text = "Office PC";
        });
        Assert.Equal("Office PC", DeviceIdentity.Name);
      }
    }

    [Fact]
    public void Closing_keeps_every_change_there_is_nothing_to_undo() {
      using (Setup s = new Setup()) {
        SettingsWindow.PickSyncFolder = start => s.SyncFolder;
        WithSettings(window => {
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          Click(window, "ButtonSyncFolderChange");
        });
        Assert.True(SyncSettings.IsOn);
        Assert.Equal(s.SyncFolder, SyncSettings.Folder);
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
          Assert.Equal("Shortcuts synced just now.", Named<TextBlock>(window, "TextSyncStatus").Text);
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
            SavePicture(window, Named<TextBlock>(window, "InfoSyncKind"), Path.Combine(folder, "sync-2-onedrive.png"));
            kind.SelectedIndex = 2;
            Named<TextBox>(window, "TextSyncFolder").Text = @"M:\My Drive\mdsho-sync";
            peers.ItemsSource = new[] { new SyncPeerRow { Name = "OFFICE-PC", LastSync = "Today 18:40", Version = "2.1.0" } };
            WpfAppHost.Pump();
            SavePicture(window, Named<TextBlock>(window, "InfoDeviceName"), Path.Combine(folder, "sync-3-folder.png"));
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
