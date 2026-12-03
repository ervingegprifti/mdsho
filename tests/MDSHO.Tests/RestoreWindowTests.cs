using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MDSHO.Controls;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The Restore window (a table of backups: When, Who, Where, Reason, Size; Browse..., Restore and Cancel) and the tray's Settings...,
  /// which opens Settings for the panel used last, or brings an open Settings to the front.
  /// </summary>
  public class RestoreWindowTests {

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    // Waits for a task of the window while the UI thread keeps running (its awaits come back on it).
    private static void WaitFor(System.Threading.Tasks.Task task) {
      DateTime end = DateTime.UtcNow.AddSeconds(10);
      while (!task.IsCompleted && DateTime.UtcNow < end) {
        WpfAppHost.Pump();
        System.Threading.Thread.Sleep(10);
      }
      Assert.True(task.IsCompleted, "timed out");
      WpfAppHost.Pump();
    }

    private static void Click(Button button) {
      button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
      WpfAppHost.Pump();
    }

    // A backup service over a temp profile, with these zips in its backup folder.
    private static BackupService Backups(TempDb db, params string[] names) {
      string profile = Path.Combine(db.Folder, "Profile");
      BackupService backups = new BackupService(new FakeClock(), "HOMEPC", profile, "2.1.0", new ScreenSetupTests.FakeTimer(), a => a());
      Directory.CreateDirectory(backups.Folder);
      foreach (string name in names) {
        DataExporter.Export(Path.Combine(backups.Folder, name), new ExportOptions { PcName = "X" });
      }
      return backups;
    }

    // Shows the window off screen, waits for its list, runs the body, closes it.
    private static void WithWindow(BackupService backups, Action<RestoreWindow> body) {
      WpfAppHost.Run(() => {
        RestoreWindow window = new RestoreWindow(backups) {
          WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false
        };
        window.Show();
        try {
          WpfAppHost.Pump();
          WaitFor(window.Loading);
          body(window);
        } finally {
          window.Close();
        }
      });
    }

    private sealed class Seams : IDisposable {
      private readonly Func<string, Window, bool> oldRestore = RestoreWindow.Restore;
      private readonly Func<Window, string, string> oldPick = RestoreWindow.PickZip;
      public readonly List<string> Restored = new List<string>();
      public bool Answer = true;
      public string Picked;
      public Seams() {
        RestoreWindow.Restore = (zip, owner) => { Restored.Add(zip); return Answer; };
        RestoreWindow.PickZip = (owner, start) => Picked;
      }
      public void Dispose() {
        RestoreWindow.Restore = oldRestore;
        RestoreWindow.PickZip = oldPick;
      }
    }

    [Fact]
    public void Has_the_dialog_look_the_five_columns_and_the_buttons() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WithWindow(Backups(db), window => {
          Assert.StartsWith("Restore", window.Title);
          Assert.True(WindowThemes.GetIsThemed(window));
          Assert.NotNull(Named<DialogTitleBar>(window, "TitleBar"));
          Assert.Equal(new[] { "When", "Who", "Where", "Reason", "Size" },
            new[] { "TextHeaderWhen", "TextHeaderWho", "TextHeaderWhere", "TextHeaderReason", "TextHeaderSize" }.Select(n => Named<TextBlock>(window, n).Text));
          Button browse = Named<Button>(window, "ButtonBrowse");
          Button restore = Named<Button>(window, "ButtonRestore");
          Button cancel = Named<Button>(window, "ButtonCancel");
          Assert.Equal("Browse...", browse.Content);
          Assert.Equal("Restore", restore.Content);
          Assert.Equal("Cancel", cancel.Content);
          Assert.Same(window.FindResource("StyleQuietButton"), browse.Style);
          Assert.Same(window.FindResource("StyleStrongButton"), restore.Style);
          Assert.Same(window.FindResource("StyleQuietButton"), cancel.Style);
          Assert.True(restore.IsDefault);
          Assert.True(cancel.IsCancel);
          // Browse at the bottom left, Restore then Cancel at the bottom right.
          Point Left(Button b) => b.TranslatePoint(new Point(0, 0), window);
          Assert.True(Left(browse).X < window.ActualWidth / 2);
          Assert.True(Left(restore).X > window.ActualWidth / 2);
          Assert.True(Left(cancel).X > Left(restore).X);
          Assert.Equal(Left(browse).Y, Left(restore).Y, 1);
        });
      }
    }

    [Fact]
    public void Lists_the_backups_newest_first_and_Restore_waits_for_a_choice() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices())
      using (Seams seams = new Seams()) {
        BackupService backups = Backups(db, "MDSHO-backup-HOMEPC-2026-11-10-080000.zip", "MDSHO-backup-WORKPC-2026-11-12-090000.zip");
        WithWindow(backups, window => {
          ListBox list = Named<ListBox>(window, "ListRestorePoints");
          List<RestorePoint> rows = list.Items.Cast<RestorePoint>().ToList();
          Assert.Equal(new[] { "WORKPC", "HOMEPC" }, rows.Select(r => r.Pc));
          Assert.Equal(new[] { "This PC", "This PC" }, rows.Select(r => r.Where));
          // Each row shows its size, under the Size header and not cut off.
          TextBlock header = Named<TextBlock>(window, "TextHeaderSize");
          foreach (RestorePoint row in rows) {
            Assert.Equal(new FileInfo(row.LocalPath).Length, row.Size);
            TextBlock cell = WpfAppHost.VisualDescendants<TextBlock>(list).Single(t => t.Text == row.SizeText && t.DataContext == row);
            // A row's own edge moves it a pixel or two from the header.
            Assert.InRange(cell.TranslatePoint(new Point(0, 0), window).X - header.TranslatePoint(new Point(0, 0), window).X, -3, 3);
            Assert.True(cell.ActualWidth > 0);
          }
          Assert.Equal(Visibility.Collapsed, Named<TextBlock>(window, "TextNote").Visibility);
          Button restore = Named<Button>(window, "ButtonRestore");
          Assert.False(restore.IsEnabled);
          list.SelectedIndex = 1;
          WpfAppHost.Pump();
          Assert.True(restore.IsEnabled);
          Click(restore);
          WaitFor(window.RestoreTask);
          Assert.Equal(new[] { Path.Combine(backups.Folder, "MDSHO-backup-HOMEPC-2026-11-10-080000.zip") }, seams.Restored);
        });
      }
    }

    [Fact]
    public void Each_row_shows_who_and_why_under_its_header_and_the_longest_reason_is_not_cut() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        string[] names = {
          "MDSHO-backup-HOMEPC-daily-2026-11-10-080000.zip",
          "MDSHO-backup-HOMEPC-exit-2026-11-10-090000.zip",
          "MDSHO-backup-HOMEPC-manual-2026-11-10-100000.zip",
          "MDSHO-backup-HOMEPC-update-2.2.16-2.2.17-2026-11-10-110000.zip",
          "MDSHO-backup-HOMEPC-dbupdate-12.22.16-12.22.17-2026-11-10-120000.zip",
          "MDSHO-backup-HOMEPC-before-sync-2026-11-10-130000.zip",
          "MDSHO-backup-HOMEPC-2026-11-10-070000.zip",
          // A long PC name: Windows allows 15 characters, and new PCs get DESKTOP- and 7 more.
          "MDSHO-backup-DESKTOP-MWQ8H4K-daily-2026-11-09-070000.zip",
        };
        WithWindow(Backups(db, names), window => {
          ListBox list = Named<ListBox>(window, "ListRestorePoints");
          List<RestorePoint> rows = list.Items.Cast<RestorePoint>().ToList();
          Assert.Equal(new[] { "Before sync", "App and DB update 12.22.16 → 12.22.17", "App update 2.2.16 → 2.2.17", "Manual", "On exit", "Daily", "—", "Daily" },
            rows.Select(r => r.Reason));
          TextBlock who = Named<TextBlock>(window, "TextHeaderWho");
          TextBlock reason = Named<TextBlock>(window, "TextHeaderReason");
          foreach (RestorePoint row in rows) {
            TextBlock pcCell = WpfAppHost.VisualDescendants<TextBlock>(list).Single(t => t.Text == row.Pc && t.DataContext == row);
            TextBlock reasonCell = WpfAppHost.VisualDescendants<TextBlock>(list).Single(t => t.Text == row.Reason && t.DataContext == row);
            Assert.InRange(pcCell.TranslatePoint(new Point(0, 0), window).X - who.TranslatePoint(new Point(0, 0), window).X, -3, 3);
            Assert.InRange(reasonCell.TranslatePoint(new Point(0, 0), window).X - reason.TranslatePoint(new Point(0, 0), window).X, -3, 3);
            // The whole reason and PC name fit their cells, so nothing is cut off with "...".
            AssertFits(reasonCell);
            AssertFits(pcCell);
          }
          // At 150% a 1366x768 screen is 910x512; leave room for the taskbar (48 at 100%), so it fits at 100%, 125% and 150%.
          Assert.InRange(window.ActualWidth, 0, 1366 / 1.5);
          Assert.InRange(window.ActualHeight, 0, (768 - 48 * 1.5) / 1.5);
          Assert.Equal(ResizeMode.CanResize, window.ResizeMode);
        });
      }
    }

    // Pictures of the window in Light and Dark with one row of each reason; only when MDSHO_SCREENSHOT_DIR names a folder.
    [Fact]
    public void Render_pictures_when_asked() {
      string folder = Environment.GetEnvironmentVariable("MDSHO_SCREENSHOT_DIR");
      if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { return; }
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        BackupService backups = Backups(db,
          "MDSHO-backup-HOMEPC-before-sync-2026-11-15-091204.zip",
          "MDSHO-backup-HOMEPC-dbupdate-2.2.16-2.2.17-2026-11-14-080512.zip",
          "MDSHO-backup-HOMEPC-update-2.2.15-2.2.16-2026-11-12-074400.zip",
          "MDSHO-backup-HOMEPC-manual-2026-11-11-183015.zip",
          "MDSHO-backup-HOMEPC-exit-2026-11-10-221000.zip",
          "MDSHO-backup-HOMEPC-daily-2026-11-10-090000.zip",
          "MDSHO-backup-HOMEPC-2026-11-01-090000.zip",
          "MDSHO-backup-DESKTOP-MWQ8H4K-daily-2026-10-31-090000.zip");
        foreach (WindowThemeKind kind in new[] { WindowThemeKind.Light, WindowThemeKind.Dark }) {
          WpfAppHost.Run(() => {
            object oldFont = Application.Current.Resources["IconFont"];
            Application.Current.Resources["IconFont"] = new System.Windows.Media.FontFamily(new Uri("pack://application:,,,/MDSHO;component/"), "./Assets/Fonts/#MDSHOFont");
            WindowThemes.Apply(kind);
            try {
              RestoreWindow window = new RestoreWindow(backups) {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false
              };
              window.Show();
              try {
                WpfAppHost.Pump();
                WaitFor(window.Loading);
                Named<ListBox>(window, "ListRestorePoints").SelectedIndex = 1;
                WpfAppHost.Pump();
                SavePicture(window, Path.Combine(folder, "restore-window-" + kind + ".png"));
              } finally {
                window.Close();
              }
            } finally {
              WindowThemes.Apply(WindowThemeKind.Light);
              Application.Current.Resources["IconFont"] = oldFont;
              WpfAppHost.Pump();
            }
          });
        }
      }
    }

    private static void SavePicture(Window window, string path) {
      FrameworkElement root = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(window, 0);
      root.UpdateLayout();
      System.Windows.Media.Imaging.RenderTargetBitmap bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
        (int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
      bitmap.Render(root);
      System.Windows.Media.Imaging.PngBitmapEncoder encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
      encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
      using (FileStream fs = File.Create(path)) { encoder.Save(fs); }
    }

    // The text needs no more width than its cell has.
    private static void AssertFits(TextBlock cell) {
      System.Windows.Media.FormattedText text = new System.Windows.Media.FormattedText(cell.Text, System.Globalization.CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight, new System.Windows.Media.Typeface(cell.FontFamily, cell.FontStyle, cell.FontWeight, cell.FontStretch),
        cell.FontSize, System.Windows.Media.Brushes.Black, System.Windows.Media.VisualTreeHelper.GetDpi(cell).PixelsPerDip);
      Assert.True(text.WidthIncludingTrailingWhitespace <= cell.ActualWidth + 0.5, cell.Text + ": " + text.WidthIncludingTrailingWhitespace + " > " + cell.ActualWidth);
    }

    [Fact]
    public void Browse_restores_the_zip_picked() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices())
      using (Seams seams = new Seams()) {
        WithWindow(Backups(db), window => {
          seams.Picked = null;
          Click(Named<Button>(window, "ButtonBrowse"));
          Assert.Empty(seams.Restored);
          seams.Picked = @"D:\elsewhere\export.zip";
          Click(Named<Button>(window, "ButtonBrowse"));
          Assert.Equal(new[] { @"D:\elsewhere\export.zip" }, seams.Restored);
        });
      }
    }

    [Fact]
    public void A_backup_in_the_sync_place_is_copied_here_before_it_is_restored() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices())
      using (Seams seams = new Seams()) {
        BackupService backups = Backups(db);
        string place = Path.Combine(db.Folder, "Sync");
        string zip = Path.Combine(place, "dev2", "backups", "MDSHO-backup-LAPTOP-2026-11-14-070000.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(zip));
        DataExporter.Export(zip, new ExportOptions { PcName = "LAPTOP" });
        backups.SyncStore = () => new FolderSyncStore(place);
        seams.Answer = false;
        WithWindow(backups, window => {
          ListBox list = Named<ListBox>(window, "ListRestorePoints");
          RestorePoint row = Assert.Single(list.Items.Cast<RestorePoint>());
          Assert.Equal("Sync folder", row.Where);
          list.SelectedIndex = 0;
          WpfAppHost.Pump();
          Click(Named<Button>(window, "ButtonRestore"));
          WaitFor(window.RestoreTask);
          string copy = Assert.Single(seams.Restored);
          Assert.NotEqual(zip, copy);
          Assert.Equal("MDSHO-backup-LAPTOP-2026-11-14-070000.zip", Path.GetFileName(copy));
          // Not restored (No to the question): the copy is cleaned up and the window stays.
          Assert.False(File.Exists(copy));
          Assert.True(window.IsVisible);
        });
      }
    }

    [Fact]
    public void An_unreachable_sync_place_shows_the_note() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        BackupService backups = Backups(db, "MDSHO-backup-HOMEPC-2026-11-10-080000.zip");
        FakeCloudStore cloud = new FakeCloudStore(SyncKinds.OneDrive) { Offline = true };
        backups.SyncStore = () => cloud;
        WithWindow(backups, window => {
          TextBlock note = Named<TextBlock>(window, "TextNote");
          Assert.Equal(Visibility.Visible, note.Visibility);
          Assert.Contains("OneDrive", note.Text);
          Assert.Single(Named<ListBox>(window, "ListRestorePoints").Items);
        });
      }
    }

    [Fact]
    public void No_backups_says_so() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WithWindow(Backups(db), window => {
          TextBlock note = Named<TextBlock>(window, "TextNote");
          Assert.Equal(Visibility.Visible, note.Visibility);
          Assert.Contains("No backups", note.Text);
        });
      }
    }

    #region TRAY SETTINGS
    [Fact]
    public void Tray_Settings_opens_Settings_for_a_panel_and_brings_an_open_one_to_the_front() {
      using (TempDb db = new TempDb())
      using (FakeAppServices fake = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          PanelViewModel w = new AppViewModel().AddPanel("TEST", 100, 100);
          PanelView view = new PanelView(w) { ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000 };
          view.Show();
          Func<Window, bool?> old = PanelView.ShowSettingsDialog;
          List<Window> shown = new List<Window>();
          try {
            WpfAppHost.Pump();
            PanelView.ShowSettingsDialog = s => {
              shown.Add(s);
              Assert.Same(s, PanelView.OpenSettings);
              // Settings... again while it is open: no second window.
              App.ShowSettings(null);
              return false;
            };
            using (System.Windows.Forms.ContextMenuStrip menu = App.CreateTrayMenu(null, () => new IconGlyphs(true))) {
              menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Single(i => i.Text == "Settings...").PerformClick();
            }
            WpfAppHost.Pump();
            SettingsWindow settings = Assert.IsType<SettingsWindow>(Assert.Single(shown));
            Assert.Same(w, settings.DataContext);
            Assert.Null(PanelView.OpenSettings);
            settings.Close();
          } finally {
            PanelView.ShowSettingsDialog = old;
            view.Close();
          }
        });
      }
    }
    #endregion TRAY SETTINGS
  }
}
