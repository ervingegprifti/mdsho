using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MDSHO.Common;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>
  /// A panel's Settings window, in pages chosen from the list on the left. Changes show live; closing without Apply undoes them.
  /// The shortcut, the screen setups setting, the window theme, the backup and the sync settings are app-wide and change only on Apply.
  /// </summary>
  public partial class SettingsWindow : Window {
    private readonly IconGlyphs icons;
    private bool closeWithoutApply = true;
    private readonly ShortcutRecorder recorder;

    /// <summary>The AppSettings key of the page Settings opens on: the page's name, for example "Keyboard".</summary>
    public const string PageSettingKey = "SettingsPage";

    /// <summary>Asks for a folder, starting in the one given; returns null when cancelled. Tests replace it.</summary>
    public static System.Func<string, string> PickFolder { get; set; } = start => {
      Microsoft.Win32.OpenFolderDialog dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Backup folder", InitialDirectory = System.IO.Directory.Exists(start) ? start : "" };
      return dialog.ShowDialog() == true ? dialog.FolderName : null;
    };

    /// <summary>Asks for the sync folder, starting in the one given; returns null when cancelled. Tests replace it.</summary>
    public static System.Func<string, string> PickSyncFolder { get; set; } = start => {
      Microsoft.Win32.OpenFolderDialog dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Sync folder", InitialDirectory = System.IO.Directory.Exists(start) ? start : "" };
      return dialog.ShowDialog() == true ? dialog.FolderName : null;
    };

    /// <summary>The modifier keys held now. Tests replace it.</summary>
    public static System.Func<System.Windows.Input.ModifierKeys> KeyboardModifiers { get; set; } = () => System.Windows.Input.Keyboard.Modifiers;

    /// <summary>Creates the Settings window for a panel window and remembers the current settings so closing without Apply restores them.</summary>
    public SettingsWindow(DesktopWindowViewModel desktopWindow) {
      InitializeComponent();
      DesktopWindowAppearance a = desktopWindow.Appearance;
      this.Title = "Settings: " + a.Title + Common.LabOptions.Current.TitleSuffix;
#if DEBUG
      this.Title += " DEBUG";
#endif
      this.DataContext = desktopWindow;
      // Opens on the page used last, on this PC.
      ShowPage(ReadSavedPage());
      this.Closed += (s, e) => SavePage();
      // Every outer margin of the page and of the Apply bar equals the Apply button height, like Run command and Colours.
      // The list starts at the same height, so its first item lines up with the page title.
      this.ButtonApply.SizeChanged += (s, e) => {
        Thickness margin = new Thickness(this.ButtonApply.ActualHeight);
        this.PanelBody.Margin = margin;
        this.FooterContent.Margin = margin;
        this.ListSettingsPages.Padding = new Thickness(0, margin.Top, 0, margin.Top);
      };
      // The window icon and the title bar's gear follow the window's Solid icons setting, also while it is changed here.
      this.icons = a.Icons;
      ShowIcons();
      System.ComponentModel.PropertyChangedEventHandler iconsChanged = (s, e) => ShowIcons();
      this.icons.PropertyChanged += iconsChanged;
      this.Closed += (s, e) => this.icons.PropertyChanged -= iconsChanged;

      // Solid icons, Single click to open and Show version in title save themselves when they change; closing without
      // Apply puts them back (which saves the old values again).
      (bool solidIcons, bool singleClickToOpen, bool showVersionInTitle) old = (a.SolidIcons, a.SingleClickToOpen, a.ShowVersionInTitle);
      this.Closing += (s, e) => {
        if (this.closeWithoutApply) {
          a.SolidIcons = old.solidIcons;
          a.SingleClickToOpen = old.singleClickToOpen;
          a.ShowVersionInTitle = old.showVersionInTitle;
        }
      };
      // Keyboard shortcut: nothing changes until Apply.
      this.recorder = new ShortcutRecorder(AppServices.Current.BringToFront);
      this.PanelShortcut.DataContext = this.recorder;
      this.ButtonShortcutBox.Click += (s, e) => {
        this.recorder.StartRecording();
        this.ButtonShortcutBox.Focus();
      };
      this.ButtonShortcutBox.PreviewKeyDown += ShortcutBox_PreviewKeyDown;
      // A click elsewhere stops recording.
      this.ButtonShortcutBox.LostKeyboardFocus += (s, e) => this.recorder.Cancel();
      this.ButtonShortcutDefault.Click += (s, e) => this.recorder.UseDefault();
      this.ButtonShortcutOff.Click += (s, e) => this.recorder.TurnOff();
      // Closing while recording makes the saved shortcut work again.
      this.Closed += (s, e) => this.recorder.Cancel();
      // Screen setups: saved only on Apply.
      this.CheckRememberScreenSetups.IsChecked = AppServices.Current.ScreenSetups.Enabled;
      // Window theme: shown at once, saved on Apply; closing without Apply goes back.
      ShowWindowTheme(AppServices.Current.WindowTheme.Choice);
      RoutedEventHandler preview = (s, e) => AppServices.Current.WindowTheme.Preview(ChosenWindowTheme());
      this.RadioThemeSameAsWindows.Checked += preview;
      this.RadioThemeLight.Checked += preview;
      this.RadioThemeDark.Checked += preview;
      this.Closed += (s, e) => AppServices.Current.WindowTheme.Preview(null);
      // Backups: on/off, folder and keep count are saved on Apply; Back up now acts at once, with the folder shown.
      BackupService backups = AppServices.Current.Backups;
      this.CheckBackupOn.IsChecked = backups.IsOn;
      this.TextBackupFolder.Text = backups.Folder;
      foreach (int keep in BackupService.KeepChoices) {
        this.ComboBackupKeep.Items.Add(keep);
      }
      this.ComboBackupKeep.SelectedItem = backups.Keep;
      // Text history: how many earlier texts each note, snippet and comment keeps; saved on Apply.
      foreach (int keep in TextHistorySetting.Choices) {
        this.ComboTextHistoryKeep.Items.Add(keep);
      }
      this.ComboTextHistoryKeep.SelectedItem = TextHistorySetting.Keep;
      ShowBackupState(backups);
      this.ButtonBackupFolderChange.Click += (s, e) => {
        string chosen = PickFolder(this.TextBackupFolder.Text);
        if (!string.IsNullOrEmpty(chosen)) {
          this.TextBackupFolder.Text = chosen;
        }
      };
      this.ButtonBackupFolderOpen.Click += (s, e) => {
        try {
          System.IO.Directory.CreateDirectory(this.TextBackupFolder.Text);
          AppServices.Current.Shell.OpenFolder(this.TextBackupFolder.Text);
        } catch (System.Exception ex) {
          ErrorDialog.ShowDialog("The backup folder could not be opened.", ex);
        }
      };
      this.ButtonBackUpNow.Click += (s, e) => {
        backups.BackUpNow(this.TextBackupFolder.Text, (int)this.ComboBackupKeep.SelectedItem);
        ShowBackupState(backups);
      };
      // An hourly backup can finish while Settings is open, on another thread.
      System.Action backupsChanged = () => this.Dispatcher.BeginInvoke(new System.Action(() => ShowBackupState(backups)));
      backups.Changed += backupsChanged;
      this.Closed += (s, e) => backups.Changed -= backupsChanged;

      // Sync: on/off, folder and this PC's name are saved on Apply; Sync now acts at once.
      SyncService sync = AppServices.Current.Sync;
      this.CheckSyncOn.IsChecked = sync.IsOn;
      this.TextSyncFolder.Text = SyncSettings.Folder;
      this.TextDeviceName.Text = DeviceIdentity.Name;
      this.TextSyncBackupNotice.Text = sync.TakeBackupNotice() ?? "";
      // "Syncing" with moving dots while a small round runs.
      this.syncDots.Tick += (s, e) => {
        this.syncDotsTick++;
        this.TextSyncStatus.Text = SyncingText(this.syncDotsTick);
      };
      this.Closed += (s, e) => this.syncDots.Stop();
      ShowSyncState(sync);
      // Sync through: the kind is saved on Apply; Connect and Disconnect act at once.
      SelectSyncKind(SyncSettings.KindToShow);
      ShowSyncKind(sync);
      this.ComboSyncKind.SelectionChanged += (s, e) => {
        ShowSyncError(null);
        ShowSyncKind(sync);
      };
      this.ButtonSyncConnect.Click += async (s, e) => {
        string kind = SelectedSyncKind;
        ShowSyncError(null);
        this.ButtonSyncConnect.IsEnabled = false;
        try {
          SyncConnect result = await sync.ConnectAsync(kind, url => AppServices.Current.Shell.OpenUrl(url));
          ShowSyncError(result.Ok ? null : result.Error);
        } finally {
          ShowSyncKind(sync);
        }
      };
      this.ButtonSyncDisconnect.Click += async (s, e) => {
        this.ButtonSyncDisconnect.IsEnabled = false;
        await sync.DisconnectAsync(SelectedSyncKind);
        this.CheckSyncOn.IsChecked = sync.IsOn;
        ShowSyncKind(sync);
      };
      this.ButtonSyncFolderChange.Click += (s, e) => {
        string chosen = PickSyncFolder(this.TextSyncFolder.Text);
        if (!string.IsNullOrEmpty(chosen)) {
          this.TextSyncFolder.Text = chosen;
          ShowSyncError(null);
        }
      };
      this.ButtonSyncFolderOpen.Click += (s, e) => {
        try {
          if (System.IO.Directory.Exists(this.TextSyncFolder.Text)) {
            AppServices.Current.Shell.OpenFolder(this.TextSyncFolder.Text);
          }
        } catch (System.Exception ex) {
          ErrorDialog.ShowDialog("The sync folder could not be opened.", ex);
        }
      };
      this.ButtonSyncNow.Click += (s, e) => {
        sync.SyncNow();
        ShowSyncState(sync);
      };
      // A round can finish while Settings is open, on another thread.
      System.Action syncChanged = () => this.Dispatcher.BeginInvoke(new System.Action(() => ShowSyncState(sync)));
      sync.Changed += syncChanged;
      this.Closed += (s, e) => sync.Changed -= syncChanged;

      this.ButtonApply.Click += (s, e) => {
        try {
          // Another app holds the new shortcut: stay open and show the red hint.
          if (!this.recorder.Apply()) {
            this.PageItemKeyboard.IsSelected = true;
            return;
          }
        } catch (System.Exception ex) {
          ErrorDialog.ShowDialog(ex);
          return;
        }
        try {
          bool remember = this.CheckRememberScreenSetups.IsChecked == true;
          if (remember != AppServices.Current.ScreenSetups.Enabled) {
            AppServices.Current.ScreenSetups.SetEnabled(remember);
          }
        } catch (System.Exception ex) {
          ErrorDialog.ShowDialog(ex);
          return;
        }
        try {
          WindowThemeChoice theme = ChosenWindowTheme();
          if (theme != AppServices.Current.WindowTheme.Choice) {
            AppServices.Current.WindowTheme.SetChoice(theme);
          } else {
            AppServices.Current.WindowTheme.Preview(null);
          }
        } catch (System.Exception ex) {
          ErrorDialog.ShowDialog(ex);
          return;
        }
        try {
          bool on = this.CheckBackupOn.IsChecked == true;
          string folder = this.TextBackupFolder.Text;
          int keep = (int)this.ComboBackupKeep.SelectedItem;
          if (on != backups.IsOn || folder != backups.Folder || keep != backups.Keep) {
            backups.Save(on, folder, keep);
          }
        } catch (System.Exception ex) {
          ErrorDialog.ShowDialog(ex);
          return;
        }
        try {
          int keep = (int)this.ComboTextHistoryKeep.SelectedItem;
          if (keep != TextHistorySetting.Keep) {
            TextHistorySetting.SetKeep(keep);
          }
        } catch (System.Exception ex) {
          ErrorDialog.ShowDialog(ex);
          return;
        }
        try {
          if (!ApplySync(sync)) {
            this.PageItemSync.IsSelected = true;
            return;
          }
        } catch (System.Exception ex) {
          ErrorDialog.ShowDialog(ex);
          return;
        }
        this.closeWithoutApply = false;
        Close();
      };
    }

    private IEnumerable<ListBoxItem> PageItems => this.ListSettingsPages.Items.OfType<ListBoxItem>();

    /// <summary>Selects the page with this name, else the first page (Appearance). The panels' sync dot opens Sync.</summary>
    public void ShowPage(string name) {
      this.ListSettingsPages.SelectedItem = PageItems.FirstOrDefault(i => (string)i.Content == name) ?? PageItems.First();
    }

    private static string ReadSavedPage() {
      try {
        return DataStore.AppSettings.Get(PageSettingKey);
      } catch (System.Exception ex) {
        AppLog.Warning(ex, "The Settings page could not be read; Settings opens on Appearance");
        return null;
      }
    }

    private void SavePage() {
      try {
        if (this.ListSettingsPages.SelectedItem is ListBoxItem item) {
          DataStore.AppSettings.Set(PageSettingKey, (string)item.Content);
        }
      } catch (System.Exception ex) {
        AppLog.Warning(ex, "The Settings page could not be saved");
      }
    }

    // While recording, every key goes to the recorder, so Space or Enter don't click the box again.
    private void ShortcutBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e) {
      (Common.HotkeyModifiers modifiers, int key) = KeyInput.ToHotkey(e.Key, e.SystemKey, KeyboardModifiers());
      if (this.recorder.KeyPressed(modifiers, key)) {
        e.Handled = true;
      }
    }

    // This PC's name, then sync on (a backup first) or off. False keeps Settings open with the red line.
    private bool ApplySync(SyncService sync) {
      string name = (this.TextDeviceName.Text ?? "").Trim();
      if (name != DeviceIdentity.Name) {
        DeviceIdentity.Name = name;
      }
      bool on = this.CheckSyncOn.IsChecked == true;
      if (!on) {
        if (sync.IsOn) {
          sync.TurnOff();
        }
        return true;
      }
      string kind = SelectedSyncKind;
      if (kind != SyncKinds.Folder) {
        if (sync.IsOn && SyncSettings.Kind == kind) {
          return true;
        }
        SyncJoin cloud = sync.TurnOn(kind, SyncSettings.Folder);
        if (!cloud.Ok) {
          ShowSyncError(cloud.Error);
          return false;
        }
        return true;
      }
      string folder = this.TextSyncFolder.Text;
      if (string.IsNullOrWhiteSpace(folder)) {
        folder = PickSyncFolder("");
        if (string.IsNullOrEmpty(folder)) {
          ShowSyncError("Pick the sync folder first.");
          return false;
        }
        this.TextSyncFolder.Text = folder;
      }
      if (sync.IsOn && SyncSettings.Kind == SyncKinds.Folder && string.Equals(folder, SyncSettings.Folder, System.StringComparison.OrdinalIgnoreCase)) {
        return true;
      }
      SyncJoin join = sync.TurnOn(SyncKinds.Folder, folder);
      if (!join.Ok) {
        ShowSyncError(join.Error);
        return false;
      }
      return true;
    }

    // The kind chosen in Sync through.
    private string SelectedSyncKind => (this.ComboSyncKind.SelectedItem as ComboBoxItem)?.Tag as string ?? SyncKinds.Folder;

    private void SelectSyncKind(string kind) {
      this.ComboSyncKind.SelectedItem = this.ComboSyncKind.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == kind)
        ?? this.ComboSyncKind.Items[0];
    }

    // The folder row for Folder, the account row for Google Drive and OneDrive.
    private void ShowSyncKind(SyncService sync) {
      string kind = SelectedSyncKind;
      bool folder = kind == SyncKinds.Folder;
      this.GridSyncFolder.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;
      this.GridSyncAccount.Visibility = folder ? Visibility.Collapsed : Visibility.Visible;
      if (folder) {
        return;
      }
      bool connected = sync.IsConnected(kind);
      string account = SyncSettings.Account(kind);
      this.TextSyncAccount.Text = !connected ? "Not connected" : account.Length > 0 ? "Connected: " + account : "Connected";
      this.ButtonSyncConnect.IsEnabled = true;
      this.ButtonSyncDisconnect.IsEnabled = connected;
    }

    private void ShowSyncError(string error) {
      this.TextSyncError.Text = error ?? "";
      ShowSyncMessage();
    }

    private readonly System.Windows.Threading.DispatcherTimer syncDots = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(400) };
    private int syncDotsTick;

    /// <summary>"Syncing." then "Syncing.." then "Syncing..." and round again, for the moving dots.</summary>
    public static string SyncingText(int tick) => "Syncing" + new string('.', tick % 3 + 1);

    // The status beside Sync now, the message space under it, and the other PCs.
    private void ShowSyncState(SyncService sync) {
      string status = sync.StatusText;
      bool dots = sync.State == SyncState.Syncing && !sync.IsBigRound && status == "Syncing...";
      if (dots && !this.syncDots.IsEnabled) {
        this.syncDotsTick = 0;
        this.syncDots.Start();
      } else if (!dots) {
        this.syncDots.Stop();
      }
      this.TextSyncStatus.Text = dots ? SyncingText(this.syncDotsTick) : status;
      this.TextSyncStatusHint.Text = sync.StatusHint ?? "";
      string files = sync.ProgressText;
      this.TextSyncProgress.Text = files ?? "";
      this.ProgressSync.Value = files == null ? 0 : sync.Percent;
      this.ButtonSyncNow.IsEnabled = sync.IsOn && sync.State != SyncState.Syncing;
      this.ListSyncPeers.ItemsSource = sync.PeerRows();
      ShowSyncMessage();
    }

    // One message at a time under Sync now: an error from Apply or Connect, then a sync problem, then the bar of a big
    // round, then the backup notice.
    private void ShowSyncMessage() {
      FrameworkElement shown = this.TextSyncError.Text.Length > 0 ? this.TextSyncError
        : this.TextSyncStatusHint.Text.Length > 0 ? this.TextSyncStatusHint
        : this.TextSyncProgress.Text.Length > 0 ? this.PanelSyncProgress
        : this.TextSyncBackupNotice.Text.Length > 0 ? this.TextSyncBackupNotice : null;
      foreach (FrameworkElement e in new FrameworkElement[] { this.TextSyncError, this.TextSyncStatusHint, this.PanelSyncProgress, this.TextSyncBackupNotice }) {
        e.Visibility = e == shown ? Visibility.Visible : Visibility.Collapsed;
      }
    }

    // "Last backup: ..." and, after a failure, the red line.
    private void ShowBackupState(BackupService backups) {
      this.TextLastBackup.Text = backups.LastBackupText;
      string error = backups.LastErrorText;
      this.TextBackupError.Text = error ?? "";
      this.TextBackupError.ToolTip = error;
      this.TextBackupError.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowWindowTheme(WindowThemeChoice choice) {
      this.RadioThemeSameAsWindows.IsChecked = choice == WindowThemeChoice.SameAsWindows;
      this.RadioThemeLight.IsChecked = choice == WindowThemeChoice.Light;
      this.RadioThemeDark.IsChecked = choice == WindowThemeChoice.Dark;
    }

    private WindowThemeChoice ChosenWindowTheme() {
      if (this.RadioThemeLight.IsChecked == true) {
        return WindowThemeChoice.Light;
      }
      return this.RadioThemeDark.IsChecked == true ? WindowThemeChoice.Dark : WindowThemeChoice.SameAsWindows;
    }

    // The window icon and the title bar's icon (the gear) and close glyph, in the window's icon set.
    private void ShowIcons() {
      this.Icon = GlyphIcon.Create(this.icons.Settings);
      this.TitleBar.Glyph = this.icons.Settings;
      this.TitleBar.CloseGlyph = this.icons.Times;
    }
  }
}
