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
  /// 2.1.0, Settings > Sync: "Sync through" OneDrive, Google Drive or Folder. Folder shows the folder row; Google Drive and
  /// OneDrive show the account and one button, Connect... or Disconnect. Every change acts at once: no Apply.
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
        PanelViewModel w = new AppViewModel().AddPanel("TEST", 100, 100);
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
          Assert.False(Named<Grid>(window, "GridSyncFolder").IsVisible);
          Assert.True(Named<Grid>(window, "GridSyncAccount").IsVisible);
          Choose(window, "Folder");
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
    public void A_cloud_shows_one_button_Connect_until_it_is_connected() {
      using (new Setup(setUp: true)) {
        WithSettings(window => {
          Tick(window);
          Choose(window, "Google Drive");
          Assert.False(Named<Grid>(window, "GridSyncFolder").IsVisible);
          Assert.True(Named<Grid>(window, "GridSyncAccount").IsVisible);
          Assert.Equal("Not connected", Named<TextBox>(window, "TextSyncAccount").Text);
          Assert.Equal("Connect...", Named<Button>(window, "ButtonSyncConnect").Content);
          Assert.True(Named<Button>(window, "ButtonSyncConnect").IsEnabled);
          // One button only: no separate Disconnect.
          Assert.Null(window.FindName("ButtonSyncDisconnect"));
          Choose(window, "Folder");
          Assert.True(Named<Grid>(window, "GridSyncFolder").IsVisible);
        });
      }
    }

    [Fact]
    public void Connect_says_in_the_footer_when_a_choice_is_not_set_up_yet() {
      using (new Setup(setUp: false)) {
        WithSettings(window => {
          Tick(window);
          Choose(window, "OneDrive");
          Click(window, "ButtonSyncConnect");
          WpfAppHost.Pump();
          TextBlock footer = Named<TextBlock>(window, "TextFooterMessage");
          Assert.True(footer.IsVisible);
          Assert.Equal("OneDrive is not set up in this version of MDSHO yet.", footer.Text);
          Assert.True(footer.IsDescendantOf(Named<FrameworkElement>(window, "Footer")));
        });
      }
    }

    [Fact]
    public void A_connected_cloud_shows_the_account_and_its_button_Disconnect_forgets_it() {
      using (Setup s = new Setup(setUp: true)) {
        SyncSettings.SetRefreshToken(SyncKinds.GoogleDrive, "rt");
        SyncSettings.SetAccount(SyncKinds.GoogleDrive, "ann@example.com");
        SyncSettings.Kind = SyncKinds.GoogleDrive;
        WithSettings(window => {
          Assert.Equal("Google Drive", ((ComboBoxItem)Named<ComboBox>(window, "ComboSyncKind").SelectedItem).Content);
          Assert.Equal("Connected: ann@example.com", Named<TextBox>(window, "TextSyncAccount").Text);
          Button button = Named<Button>(window, "ButtonSyncConnect");
          Assert.Equal("Disconnect", button.Content);
          Click(window, "ButtonSyncConnect");
          for (int i = 0; i < 50 && SyncSettings.RefreshToken(SyncKinds.GoogleDrive) != null; i++) {
            System.Threading.Thread.Sleep(20);
            WpfAppHost.Pump();
          }
          WpfAppHost.Pump();
          Assert.Null(SyncSettings.RefreshToken(SyncKinds.GoogleDrive));
          Assert.Equal("Not connected", Named<TextBox>(window, "TextSyncAccount").Text);
          Assert.Equal("Connect...", button.Content);
          Assert.Contains(s.Tokens.Requests, r => r.Url.Contains("revoke"));
        });
      }
    }

    [Fact]
    public void Ticking_the_box_with_a_cloud_that_is_not_connected_says_to_connect() {
      using (new Setup(setUp: true)) {
        WithSettings(window => {
          Choose(window, "Google Drive");
          Tick(window);
          Assert.Equal("Connect to Google Drive to start syncing.", Named<TextBlock>(window, "TextSyncStatus").Text);
          Assert.False(Named<Button>(window, "ButtonSyncNow").IsEnabled);
          Assert.False(SyncSettings.IsOn);
        });
      }
    }

    [Fact]
    public void Ticking_the_box_with_a_connected_cloud_starts_syncing_at_once() {
      using (new Setup(setUp: true)) {
        SyncSettings.SetRefreshToken(SyncKinds.GoogleDrive, "rt");
        WithSettings(window => {
          Choose(window, "Google Drive");
          Tick(window);
          Assert.True(window.IsVisible);
          Assert.True(SyncSettings.IsOn);
          Assert.Equal(SyncKinds.GoogleDrive, SyncSettings.Kind);
          Assert.True(Named<Button>(window, "ButtonSyncNow").IsEnabled);
          Assert.NotEqual("Sync is off.", Named<TextBlock>(window, "TextSyncStatus").Text);
        });
      }
    }

    [Fact]
    public void Connecting_with_the_box_ticked_starts_syncing_with_no_Apply() {
      using (Setup s = new Setup(setUp: true)) {
        s.Tokens.Respond = r => r.Url.Contains("revoke") ? FakeHttp.Status(HttpStatusCode.OK)
          : FakeHttp.Json("{\"access_token\":\"at\",\"refresh_token\":\"rt-123\",\"expires_in\":3600}");
        Action<string> old = SettingsWindow.OpenBrowser;
        SettingsWindow.OpenBrowser = Browser;
        try {
          WithSettings(window => {
            Choose(window, "Google Drive");
            Tick(window);
            Click(window, "ButtonSyncConnect");
            for (int i = 0; i < 200 && !SyncSettings.IsOn; i++) {
              System.Threading.Thread.Sleep(20);
              WpfAppHost.Pump();
            }
            WpfAppHost.Pump();
            Assert.True(SyncSettings.IsOn);
            Assert.Equal("Disconnect", Named<Button>(window, "ButtonSyncConnect").Content);
            Assert.True(Named<Button>(window, "ButtonSyncNow").IsEnabled);
          });
        } finally {
          SettingsWindow.OpenBrowser = old;
        }
      }
    }

    [Fact]
    public void Connect_stays_greyed_out_while_a_sign_in_waits_also_after_changing_Sync_through() {
      using (Setup s = new Setup(setUp: true)) {
        // The browser opens but the user never signs in; the sign-in gives up after a short time here.
        s.Sync.ClientFor = p => new OAuthClient(p, s.Tokens) { SignInTimeout = TimeSpan.FromSeconds(2) };
        Action<string> old = SettingsWindow.OpenBrowser;
        SettingsWindow.OpenBrowser = url => { };
        try {
          WithSettings(window => {
            Tick(window);
            Choose(window, "Google Drive");
            Button button = Named<Button>(window, "ButtonSyncConnect");
            Assert.True(button.IsEnabled);
            Click(window, "ButtonSyncConnect");
            Assert.False(button.IsEnabled);
            Choose(window, "OneDrive");
            Assert.False(button.IsEnabled);
            Choose(window, "Google Drive");
            Assert.False(button.IsEnabled);
            // Once the sign-in gave up, Connect can be clicked again.
            for (int i = 0; i < 300 && !button.IsEnabled; i++) {
              System.Threading.Thread.Sleep(20);
              WpfAppHost.Pump();
            }
            Assert.True(button.IsEnabled);
          });
        } finally {
          SettingsWindow.OpenBrowser = old;
        }
      }
    }

    // The browser: follows the sign-in page straight back to MDSHO with a code.
    private static void Browser(string url) {
      var q = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
      System.Threading.Tasks.Task.Run(async () => {
        using (System.Net.Http.HttpClient b = new System.Net.Http.HttpClient()) {
          await b.GetStringAsync(q["redirect_uri"] + "?code=c&state=" + Uri.EscapeDataString(q["state"]));
        }
      });
    }

    [Fact]
    public void Another_place_while_syncing_asks_first_and_No_keeps_syncing_there() {
      using (new Setup(setUp: true)) {
        SyncSettings.SetRefreshToken(SyncKinds.GoogleDrive, "rt");
        Func<Window, string, bool> old = SettingsWindow.ConfirmSyncSwitch;
        List<string> asked = new List<string>();
        bool answer = false;
        SettingsWindow.ConfirmSyncSwitch = (w, q) => { asked.Add(q); return answer; };
        try {
          WithSettings(window => {
            Choose(window, "Google Drive");
            Tick(window);
            Assert.True(SyncSettings.IsOn);
            Choose(window, "Folder");
            Assert.Equal("Switch this PC from Google Drive to Folder? It stops syncing through Google Drive.", asked.Single());
            Assert.Equal("Google Drive", ((ComboBoxItem)Named<ComboBox>(window, "ComboSyncKind").SelectedItem).Content);
            Assert.True(SyncSettings.IsOn);
            answer = true;
            Choose(window, "OneDrive");
            Assert.False(SyncSettings.IsOn);
            Assert.Equal("Connect to OneDrive to start syncing.", Named<TextBlock>(window, "TextSyncStatus").Text);
          });
        } finally {
          SettingsWindow.ConfirmSyncSwitch = old;
        }
      }
    }
  }
}
