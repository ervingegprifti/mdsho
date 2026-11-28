using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.1.0, Settings > Sync: "Sync through" Folder, Google Drive or OneDrive. Folder shows the folder row as before; Google
  /// Drive and OneDrive show the account with Connect... and Disconnect, and that every PC must use the same choice.
  /// </summary>
  public class SettingsSyncCloudTests {

    private sealed class Setup : IDisposable {
      public readonly TempDb Db = new TempDb();
      public readonly FakeAppServices Services = new FakeAppServices();
      public readonly FakeClock Clock = new FakeClock();
      public readonly SyncService Sync;
      public readonly FakeHttp Tokens = new FakeHttp(r => FakeHttp.Status(HttpStatusCode.OK));
      private readonly Func<string, string> originalPicker = SettingsWindow.PickSyncFolder;

      public Setup(bool setUp) {
        string profile = Path.Combine(Db.Folder, "Profile");
        Directory.CreateDirectory(profile);
        BackupService backups = new BackupService(Clock, "HOMEPC", profile, "2.1.0", new ScreenSetupTests.FakeTimer(), a => a());
        Services.Services.Backups = backups;
        Sync = new SyncService(Clock, "2.1.0", new ScreenSetupTests.FakeTimer(), a => a(), backups, () => new HashSet<long>(), r => { }) {
          ProviderFor = kind => kind == SyncKinds.GoogleDrive ? OAuthProviders.Google(setUp ? "gid" : "", "s")
            : kind == SyncKinds.OneDrive ? OAuthProviders.Microsoft(setUp ? "mid" : "") : null,
          ClientFor = p => new OAuthClient(p, Tokens),
          CloudHandler = new FakeGoogleDrive().Http()
        };
        Services.Services.Sync = Sync;
        SettingsWindow.PickSyncFolder = start => throw new InvalidOperationException("The folder picker was opened in a test.");
      }

      public void Dispose() {
        SettingsWindow.PickSyncFolder = originalPicker;
        Services.Dispose();
        Db.Dispose();
      }
    }

    private static void WithSettings(Action<SettingsWindow> check) {
      WpfAppHost.Run(() => {
        DesktopWindowViewModel w = new AppViewModel().AddWindow("TEST", 100, 100);
        SettingsWindow settings = new SettingsWindow(w) {
          WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false
        };
        settings.Show();
        WpfAppHost.Pump();
        ((ListBox)settings.FindName("ListSettingsPages")).Items.Cast<ListBoxItem>().Single(i => (string)i.Content == "Sync").IsSelected = true;
        WpfAppHost.Pump();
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

    private static T Named<T>(FrameworkElement root, string name) where T : class => Assert.IsAssignableFrom<T>(root.FindName(name));

    private static void Click(SettingsWindow window, string button) {
      Named<Button>(window, button).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
      WpfAppHost.Pump();
    }

    // The tooltip text of an (i) icon.
    private static string Tip(SettingsWindow window, string info) {
      return Assert.IsType<TextBlock>(Named<TextBlock>(window, info).ToolTip).Text;
    }

    // Ticks Keep this PC in sync, so the rows under it are no longer grey (nothing is saved before Apply).
    private static void Tick(SettingsWindow window) {
      Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
      WpfAppHost.Pump();
    }

    private static void Choose(SettingsWindow window, string kind) {
      ComboBox list = Named<ComboBox>(window, "ComboSyncKind");
      list.SelectedItem = list.Items.Cast<ComboBoxItem>().Single(i => (string)i.Content == kind);
      WpfAppHost.Pump();
      window.UpdateLayout();
      WpfAppHost.Pump();
    }

    [Fact]
    public void Sync_through_lists_OneDrive_first_and_a_new_PC_starts_on_it() {
      using (new Setup(setUp: false)) {
        WithSettings(window => {
          ComboBox list = Named<ComboBox>(window, "ComboSyncKind");
          Assert.Equal(new[] { "OneDrive", "Google Drive", "Folder" }, list.Items.Cast<ComboBoxItem>().Select(i => (string)i.Content).ToArray());
          Assert.Equal("OneDrive", ((ComboBoxItem)list.SelectedItem).Content);
          Assert.Equal("Sync through", Named<TextBlock>(window, "TextSyncKindLabel").Text);
          Assert.Equal("Account", Named<TextBlock>(window, "TextSyncPlaceLabel").Text);
          Assert.False(Named<Grid>(window, "GridSyncFolder").IsVisible);
          Assert.True(Named<Grid>(window, "GridSyncAccount").IsVisible);
          Choose(window, "Folder");
          Assert.Equal("Folder", Named<TextBlock>(window, "TextSyncPlaceLabel").Text);
          Assert.True(Named<Grid>(window, "GridSyncFolder").IsVisible);
        });
      }
    }

    [Fact]
    public void A_PC_that_syncs_through_a_folder_since_2_0_still_shows_Folder() {
      using (Setup s = new Setup(setUp: false)) {
        // 2.0.0 saved no kind, only the folder.
        SyncSettings.Save(false, @"M:\My Drive\mdsho-sync");
        WithSettings(window => {
          Assert.Equal("Folder", ((ComboBoxItem)Named<ComboBox>(window, "ComboSyncKind").SelectedItem).Content);
          Assert.Equal(@"M:\My Drive\mdsho-sync", Named<TextBox>(window, "TextSyncFolder").Text);
        });
      }
    }

    [Fact]
    public void A_cloud_shows_its_account_row_and_says_every_PC_must_use_the_same_choice() {
      using (new Setup(setUp: true)) {
        WithSettings(window => {
          Tick(window);
          Choose(window, "Google Drive");
          Assert.False(Named<Grid>(window, "GridSyncFolder").IsVisible);
          Assert.True(Named<Grid>(window, "GridSyncAccount").IsVisible);
          Assert.Equal("Not connected", Named<TextBox>(window, "TextSyncAccount").Text);
          Assert.Equal("Connect...", Named<Button>(window, "ButtonSyncConnect").Content);
          Assert.True(Named<Button>(window, "ButtonSyncConnect").IsEnabled);
          Assert.False(Named<Button>(window, "ButtonSyncDisconnect").IsEnabled);
          Assert.Contains("Every PC must use the same choice", Tip(window, "InfoSyncPlace"));
          Choose(window, "Folder");
          Assert.Contains("same one on each PC", Tip(window, "InfoSyncPlace"));
        });
      }
    }

    [Fact]
    public void Connect_says_when_a_choice_is_not_set_up_yet() {
      using (new Setup(setUp: false)) {
        WithSettings(window => {
          Choose(window, "OneDrive");
          Click(window, "ButtonSyncConnect");
          WpfAppHost.Pump();
          TextBlock error = Named<TextBlock>(window, "TextSyncError");
          Assert.True(error.IsVisible);
          Assert.Equal("OneDrive is not set up in this version of MDSHO yet.", error.Text);
        });
      }
    }

    [Fact]
    public void A_connected_cloud_shows_the_account_and_Disconnect_forgets_it() {
      using (Setup s = new Setup(setUp: true)) {
        SyncSettings.SetRefreshToken(SyncKinds.GoogleDrive, "rt");
        SyncSettings.SetAccount(SyncKinds.GoogleDrive, "ann@example.com");
        SyncSettings.Kind = SyncKinds.GoogleDrive;
        WithSettings(window => {
          Assert.Equal("Google Drive", ((ComboBoxItem)Named<ComboBox>(window, "ComboSyncKind").SelectedItem).Content);
          Tick(window);
          Assert.Equal("Connected: ann@example.com", Named<TextBox>(window, "TextSyncAccount").Text);
          Assert.True(Named<Button>(window, "ButtonSyncDisconnect").IsEnabled);
          Click(window, "ButtonSyncDisconnect");
          for (int i = 0; i < 50 && SyncSettings.RefreshToken(SyncKinds.GoogleDrive) != null; i++) {
            System.Threading.Thread.Sleep(20);
            WpfAppHost.Pump();
          }
          WpfAppHost.Pump();
          Assert.Null(SyncSettings.RefreshToken(SyncKinds.GoogleDrive));
          Assert.Equal("Not connected", Named<TextBox>(window, "TextSyncAccount").Text);
          Assert.Contains(s.Tokens.Requests, r => r.Url.Contains("revoke"));
        });
      }
    }

    [Fact]
    public void Apply_on_a_cloud_that_is_not_connected_asks_to_connect_first() {
      using (new Setup(setUp: true)) {
        WithSettings(window => {
          Choose(window, "Google Drive");
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          Click(window, "ButtonApply");
          Assert.True(window.IsVisible);
          Assert.Equal("Connect to Google Drive first.", Named<TextBlock>(window, "TextSyncError").Text);
          Assert.False(SyncSettings.IsOn);
        });
      }
    }

    [Fact]
    public void Apply_on_a_connected_cloud_turns_sync_on_there() {
      using (new Setup(setUp: true)) {
        SyncSettings.SetRefreshToken(SyncKinds.GoogleDrive, "rt");
        WithSettings(window => {
          Choose(window, "Google Drive");
          Named<CheckBox>(window, "CheckSyncOn").IsChecked = true;
          Click(window, "ButtonApply");
          Assert.False(window.IsVisible);
          Assert.True(SyncSettings.IsOn);
          Assert.Equal(SyncKinds.GoogleDrive, SyncSettings.Kind);
        });
      }
    }
  }
}
