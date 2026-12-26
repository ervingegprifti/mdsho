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
  /// The Settings window, in pages chosen from the list on the left. Every change acts at once: there is no Apply, and
  /// closing just closes. Long messages (errors in red, notices in grey) show in the footer for the page shown.
  /// </summary>
  public partial class SettingsWindow : Window {
    private readonly IconGlyphs icons;
    private ShortcutRecorder recorder;
    // The footer message of each page: its text and whether it is a problem (red).
    private readonly Dictionary<ListBoxItem, (string Text, bool Error)> messages = new Dictionary<ListBoxItem, (string, bool)>();
    // A Connect or turn-on error on the Sync page, shown before the sync status.
    private string syncError;
    private string syncBackupNotice;
    // The kind shown before a change, to go back when a switch is cancelled.
    private string shownSyncKind;
    private bool showingSyncKind;
    // True while Connect... waits for the sign-in in the browser: Connect stays greyed out, whatever the kind shown.
    private bool connecting;

    /// <summary>The AppSettings key of the page Settings opens on: the page's name, for example "Backups".</summary>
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

    /// <summary>Asks before this PC moves to another sync place (the question; true for Yes). Tests replace it.</summary>
    public static System.Func<Window, string, bool> ConfirmSyncSwitch { get; set; } = (owner, question) =>
      MdshoMessage.Show(owner, "Sync", question, MessageIcon.Warning, MessageButtons.YesNo, MessageResult.No) == MessageResult.Yes;

    /// <summary>Opens the Restore window over Settings. Tests replace it.</summary>
    public static System.Action<Window> ShowRestore { get; set; } = owner => App.ShowRestoreWindow(owner);

    /// <summary>Exports the data to a file the user picks. Tests replace it.</summary>
    public static System.Action<Window> ExportData { get; set; } = owner => ((App)Application.Current).ExportData(owner);

    /// <summary>Opens the sign-in page in the browser. Tests replace it.</summary>
    public static System.Action<string> OpenBrowser { get; set; } = url => AppServices.Current.Shell.OpenUrl(url);

    /// <summary>The modifier keys held now. Tests replace it.</summary>
    public static System.Func<System.Windows.Input.ModifierKeys> KeyboardModifiers { get; set; } = () => System.Windows.Input.Keyboard.Modifiers;

    /// <summary>Creates the Settings window, opened from a panel (its icons and title).</summary>
    public SettingsWindow(PanelViewModel panel) {
      InitializeComponent();
      PanelAppearance a = panel.Appearance;
      this.Title = (a.IsNameBlurred ? "Settings" : "Settings: " + a.Title) + Common.LabOptions.Current.TitleSuffix;
#if DEBUG
      this.Title += " DEBUG";
#endif
      this.DataContext = panel;
      // Opens on the page used last, on this PC.
      ShowPage(ReadSavedPage());
      ShowFooter();
      this.ListSettingsPages.SelectionChanged += (s, e) => ShowFooter();
      this.Closed += (s, e) => SavePage();
      // The window icon and the title bar's gear follow the Solid icons setting, also while it is changed here.
      this.icons = a.Icons;
      ShowIcons();
      System.ComponentModel.PropertyChangedEventHandler iconsChanged = (s, e) => ShowIcons();
      this.icons.PropertyChanged += iconsChanged;
      this.Closed += (s, e) => this.icons.PropertyChanged -= iconsChanged;

      InitializeKeyboard();
      InitializeAppearanceAndGeneral();
      InitializeBackups();
      InitializeSync();
    }

    #region PAGES AND FOOTER
    private IEnumerable<ListBoxItem> PageItems => this.ListSettingsPages.Items.OfType<ListBoxItem>();

    /// <summary>Selects the page with this name, else the first page (General). The panels' sync dot opens Sync.
    /// The old Keyboard and Screens pages are now part of General.</summary>
    public void ShowPage(string name) {
      this.ListSettingsPages.SelectedItem = PageItems.FirstOrDefault(i => (string)i.Content == name) ?? PageItems.First();
    }

    private static string ReadSavedPage() {
      try {
        return DataStore.AppSettings.Get(PageSettingKey);
      } catch (System.Exception ex) {
        AppLog.Warning(ex, "The Settings page could not be read; Settings opens on General");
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

    // Sets a page's footer message (null for none).
    private void SetMessage(ListBoxItem page, string text, bool error) {
      if (string.IsNullOrEmpty(text)) {
        this.messages.Remove(page);
      } else {
        this.messages[page] = (text, error);
      }
      ShowFooter();
    }

    // The footer shows the message of the page shown.
    private void ShowFooter() {
      ListBoxItem page = this.ListSettingsPages.SelectedItem as ListBoxItem;
      bool hasMessage = page != null && this.messages.ContainsKey(page);
      if (!hasMessage) {
        this.TextFooterMessage.Text = "";
        this.TextFooterMessage.Visibility = Visibility.Collapsed;
        return;
      }
      (string text, bool error) = this.messages[page];
      this.TextFooterMessage.Text = text;
      this.TextFooterMessage.ToolTip = text;
      this.TextFooterMessage.SetResourceReference(TextBlock.ForegroundProperty, error ? "Theme.HintErrorText" : "Theme.TextSecondary");
      this.TextFooterMessage.Visibility = Visibility.Visible;
    }
    #endregion PAGES AND FOOTER

    #region KEYBOARD
    // The shortcut takes effect as soon as it is recorded; its hints go in the footer.
    private void InitializeKeyboard() {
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
      System.ComponentModel.PropertyChangedEventHandler hintChanged = (s, e) => ShowShortcutHint();
      this.recorder.PropertyChanged += hintChanged;
      ShowShortcutHint();
    }

    // The usual hint is in the (i); the others (recording, Off, a refused shortcut) go in the footer.
    private void ShowShortcutHint() {
      string hint = this.recorder.Hint;
      SetMessage(this.PageItemGeneral, hint == ShortcutRecorder.NormalHint ? null : hint, this.recorder.HintIsError);
    }

    // While recording, every key goes to the recorder, so Space or Enter don't click the box again.
    private void ShortcutBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e) {
      (Common.HotkeyModifiers modifiers, int key) = KeyInput.ToHotkey(e.Key, e.SystemKey, KeyboardModifiers());
      if (this.recorder.KeyPressed(modifiers, key)) {
        e.Handled = true;
      }
    }
    #endregion KEYBOARD

    #region APPEARANCE, GENERAL AND SCREENS
    private void InitializeAppearanceAndGeneral() {
      // Icons, Single click to open and Show version in title are bound and save themselves.
      ShowWindowTheme(AppServices.Current.WindowTheme.Choice);
      RoutedEventHandler theme = (s, e) => Act(() => {
        WindowThemeChoice choice = ChosenWindowTheme();
        if (choice != AppServices.Current.WindowTheme.Choice) {
          AppServices.Current.WindowTheme.SetChoice(choice);
        }
      });
      this.RadioThemeSameAsWindows.Checked += theme;
      this.RadioThemeLight.Checked += theme;
      this.RadioThemeDark.Checked += theme;

      foreach (int keep in TextHistorySetting.Choices) {
        this.ComboTextHistoryKeep.Items.Add(keep);
      }
      this.ComboTextHistoryKeep.SelectedItem = TextHistorySetting.Keep;
      this.ComboTextHistoryKeep.SelectionChanged += (s, e) => Act(() => {
        if (this.ComboTextHistoryKeep.SelectedItem is int keep && keep != TextHistorySetting.Keep) {
          TextHistorySetting.SetKeep(keep);
        }
      });

      this.CheckRememberScreenSetups.IsChecked = AppServices.Current.ScreenSetups.Enabled;
      RoutedEventHandler remember = (s, e) => Act(() => {
        bool on = this.CheckRememberScreenSetups.IsChecked == true;
        if (on != AppServices.Current.ScreenSetups.Enabled) {
          AppServices.Current.ScreenSetups.SetEnabled(on);
        }
      });
      this.CheckRememberScreenSetups.Checked += remember;
      this.CheckRememberScreenSetups.Unchecked += remember;
    }

    // Runs a change; an unexpected failure shows the error dialog instead of closing Settings.
    private static void Act(System.Action change) {
      try {
        change();
      } catch (System.Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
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
    #endregion APPEARANCE, GENERAL AND SCREENS

    #region BACKUPS
    private void InitializeBackups() {
      BackupService backups = AppServices.Current.Backups;
      this.CheckBackupOn.IsChecked = backups.IsOn;
      this.TextBackupFolder.Text = backups.Folder;
      foreach (int keep in BackupService.KeepChoices) {
        this.ComboBackupKeep.Items.Add(keep);
      }
      this.ComboBackupKeep.SelectedItem = backups.Keep;
      ShowBackupState(backups);
      // Every change is saved at once.
      System.Action save = () => Act(() => {
        bool on = this.CheckBackupOn.IsChecked == true;
        string folder = this.TextBackupFolder.Text;
        int keep = this.ComboBackupKeep.SelectedItem is int k ? k : backups.Keep;
        if (on != backups.IsOn || folder != backups.Folder || keep != backups.Keep) {
          backups.Save(on, folder, keep);
        }
      });
      this.CheckBackupOn.Checked += (s, e) => save();
      this.CheckBackupOn.Unchecked += (s, e) => save();
      this.ComboBackupKeep.SelectionChanged += (s, e) => save();
      this.ButtonBackupFolderChange.Click += (s, e) => {
        string chosen = PickFolder(this.TextBackupFolder.Text);
        if (!string.IsNullOrEmpty(chosen)) {
          this.TextBackupFolder.Text = chosen;
          save();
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
        backups.BackUpNow(this.TextBackupFolder.Text, this.ComboBackupKeep.SelectedItem is int k ? k : backups.Keep);
        ShowBackupState(backups);
      };
      this.ButtonRestore.Click += (s, e) => ShowRestore(this);
      this.ButtonExport.Click += (s, e) => ExportData(this);
      // An hourly backup can finish while Settings is open, on another thread.
      System.Action backupsChanged = () => this.Dispatcher.BeginInvoke(new System.Action(() => ShowBackupState(backups)));
      backups.Changed += backupsChanged;
      this.Closed += (s, e) => backups.Changed -= backupsChanged;
    }

    // "Last backup: ..." on the page and, after a failure, the red message in the footer.
    private void ShowBackupState(BackupService backups) {
      this.TextLastBackup.Text = backups.LastBackupText;
      SetMessage(this.PageItemBackups, backups.LastErrorText, true);
    }
    #endregion BACKUPS

    #region SYNC
    private void InitializeSync() {
      SyncService sync = AppServices.Current.Sync;
      this.CheckSyncOn.IsChecked = sync.IsOn;
      this.TextSyncFolder.Text = SyncSettings.Folder;
      this.TextDeviceName.Text = DeviceIdentity.Name;
      this.syncBackupNotice = sync.TakeBackupNotice();
      // "Syncing" with moving dots while a small round runs.
      this.syncDots.Tick += (s, e) => {
        this.syncDotsTick++;
        this.TextSyncStatus.Text = SyncingText(this.syncDotsTick);
      };
      this.Closed += (s, e) => this.syncDots.Stop();
      SelectSyncKind(SyncSettings.KindToShow);
      ShowSyncKind(sync);
      ShowSyncState(sync);

      // Keep my backups here too: each backup also goes to the sync place (saved at once).
      BackupService backups = AppServices.Current.Backups;
      this.CheckSyncBackups.IsChecked = backups.KeepInSyncPlace;
      RoutedEventHandler keepBackups = (s, e) => Act(() => backups.KeepInSyncPlace = this.CheckSyncBackups.IsChecked == true);
      this.CheckSyncBackups.Checked += keepBackups;
      this.CheckSyncBackups.Unchecked += keepBackups;
      // Ticking the box starts sync as soon as the place is ready; clearing it stops sync at once.
      this.CheckSyncOn.Checked += (s, e) => StartSync(sync);
      this.CheckSyncOn.Unchecked += (s, e) => Act(() => {
        this.syncError = null;
        if (sync.IsOn) {
          sync.TurnOff();
        }
        ShowSyncState(sync);
      });
      this.ComboSyncKind.SelectionChanged += (s, e) => SyncKindChanged(sync);
      this.ButtonSyncConnect.Click += async (s, e) => {
        string kind = SelectedSyncKind;
        this.syncError = null;
        this.connecting = true;
        this.ButtonSyncConnect.IsEnabled = false;
        try {
          if (sync.IsConnected(kind)) {
            await sync.DisconnectAsync(kind);
          } else {
            SyncConnect result = await sync.ConnectAsync(kind, url => OpenBrowser(url));
            this.syncError = result.Ok ? null : result.Error;
            if (result.Ok && this.CheckSyncOn.IsChecked == true) {
              StartSync(sync);
            }
          }
        } catch (System.Exception ex) {
          // An async click handler must never let an error out: it is said in the footer.
          AppLog.Warning(ex, "Connect or Disconnect did not work");
          this.syncError = ex.Message;
        } finally {
          this.connecting = false;
          ShowSyncKind(sync);
          ShowSyncState(sync);
        }
      };
      this.ButtonSyncFolderChange.Click += (s, e) => {
        string chosen = PickSyncFolder(this.TextSyncFolder.Text);
        if (!string.IsNullOrEmpty(chosen)) {
          this.TextSyncFolder.Text = chosen;
          this.syncError = null;
          if (this.CheckSyncOn.IsChecked == true) {
            StartSync(sync);
          } else {
            // Sync stays off, but the folder is kept for when it is turned on (every change acts at once).
            Act(() => SyncSettings.Save(false, chosen));
          }
          ShowSyncState(sync);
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
      // This PC's name: saved when the box is left or Enter is pressed.
      this.TextDeviceName.LostKeyboardFocus += (s, e) => SaveDeviceName();
      this.TextDeviceName.KeyDown += (s, e) => {
        if (e.Key == System.Windows.Input.Key.Enter) {
          SaveDeviceName();
          e.Handled = true;
        }
      };
      this.Closing += (s, e) => SaveDeviceName();
      this.ButtonSyncNow.Click += (s, e) => {
        sync.SyncNow();
        ShowSyncState(sync);
      };
      // A round can finish while Settings is open, on another thread.
      System.Action syncChanged = () => this.Dispatcher.BeginInvoke(new System.Action(() => ShowSyncState(sync)));
      sync.Changed += syncChanged;
      this.Closed += (s, e) => sync.Changed -= syncChanged;
    }

    private void SaveDeviceName() {
      string name = (this.TextDeviceName.Text ?? "").Trim();
      if (name.Length > 0 && name != DeviceIdentity.Name) {
        Act(() => DeviceIdentity.Name = name);
      }
    }

    // Turns sync on through the chosen place when it is ready: a connected cloud, or a folder picked. A backup comes first.
    private void StartSync(SyncService sync) {
      Act(() => {
        this.syncError = null;
        string kind = SelectedSyncKind;
        if (kind != SyncKinds.Folder) {
          if (!sync.IsSetUp(kind)) {
            this.syncError = SyncKinds.DisplayName(kind) + " is not set up in this version of MDSHO yet.";
          } else if (sync.IsConnected(kind) && !(sync.IsOn && SyncSettings.Kind == kind)) {
            SyncJoin cloud = sync.TurnOn(kind, SyncSettings.Folder);
            this.syncError = cloud.Ok ? null : cloud.Error;
            if (cloud.Ok) {
              this.syncBackupNotice = sync.TakeBackupNotice();
            }
          }
        } else {
          string folder = this.TextSyncFolder.Text;
          bool same = sync.IsOn && SyncSettings.Kind == SyncKinds.Folder && string.Equals(folder, SyncSettings.Folder, System.StringComparison.OrdinalIgnoreCase);
          if (!string.IsNullOrWhiteSpace(folder) && !same) {
            SyncJoin join = sync.TurnOn(SyncKinds.Folder, folder);
            this.syncError = join.Ok ? null : join.Error;
            if (join.Ok) {
              this.syncBackupNotice = sync.TakeBackupNotice();
            }
          }
        }
        ShowSyncState(sync);
      });
    }

    // Another place while syncing asks first; Yes moves this PC there (sync starts when that place is ready).
    private void SyncKindChanged(SyncService sync) {
      if (this.showingSyncKind) {
        return;
      }
      string kind = SelectedSyncKind;
      if (sync.IsOn && kind != SyncSettings.Kind) {
        string from = SyncKinds.DisplayName(SyncSettings.Kind), to = SyncKinds.DisplayName(kind);
        if (!ConfirmSyncSwitch(this, "Switch this PC from " + from + " to " + to + "? It stops syncing through " + from + ".")) {
          this.showingSyncKind = true;
          SelectSyncKind(this.shownSyncKind);
          this.showingSyncKind = false;
          return;
        }
        Act(() => sync.TurnOff());
      }
      this.shownSyncKind = kind;
      this.syncError = null;
      ShowSyncKind(sync);
      if (this.CheckSyncOn.IsChecked == true) {
        StartSync(sync);
      }
      ShowSyncState(sync);
    }

    // The kind chosen in Sync through.
    private string SelectedSyncKind => (this.ComboSyncKind.SelectedItem as ComboBoxItem)?.Tag as string ?? SyncKinds.Folder;

    private void SelectSyncKind(string kind) {
      this.ComboSyncKind.SelectedItem = this.ComboSyncKind.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == kind)
        ?? this.ComboSyncKind.Items[0];
      this.shownSyncKind = SelectedSyncKind;
    }

    // The folder row for Folder; for Google Drive and OneDrive the account and one button, Connect... or Disconnect.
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
      this.ButtonSyncConnect.Content = connected ? "Disconnect" : "Connect...";
      this.ButtonSyncConnect.ToolTip = connected ? "Sign this PC out and forget the sign-in" : "Sign in in your browser";
      this.ButtonSyncConnect.IsEnabled = !this.connecting;
    }

    private readonly System.Windows.Threading.DispatcherTimer syncDots = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(400) };
    private int syncDotsTick;

    /// <summary>"Syncing." then "Syncing.." then "Syncing..." and round again, for the moving dots.</summary>
    public static string SyncingText(int tick) => "Syncing" + new string('.', tick % 3 + 1);

    // What to do before sync can start, when the box is ticked but sync is not on yet; else null.
    private string ReadyText(SyncService sync) {
      if (sync.IsOn || this.CheckSyncOn.IsChecked != true) {
        return null;
      }
      string kind = SelectedSyncKind;
      if (kind == SyncKinds.Folder) {
        return string.IsNullOrWhiteSpace(this.TextSyncFolder.Text) ? "Pick the sync folder to start syncing." : null;
      }
      return sync.IsConnected(kind) ? null : "Connect to " + SyncKinds.DisplayName(kind) + " to start syncing.";
    }

    // The status beside Sync now, the footer message and bar, and the other PCs.
    private void ShowSyncState(SyncService sync) {
      string status = ReadyText(sync) ?? sync.StatusText;
      bool dots = sync.State == SyncState.Syncing && !sync.IsBigRound && status == "Syncing...";
      if (dots && !this.syncDots.IsEnabled) {
        this.syncDotsTick = 0;
        this.syncDots.Start();
      } else if (!dots) {
        this.syncDots.Stop();
      }
      this.TextSyncStatus.Text = dots ? SyncingText(this.syncDotsTick) : status;
      string files = sync.ProgressText;
      this.TextSyncProgress.Text = files ?? "";
      this.ProgressSync.Value = files == null ? 0 : sync.Percent;
      // The bar under Sync now shows only during a big sync.
      this.PanelSyncProgress.Visibility = files == null ? Visibility.Hidden : Visibility.Visible;
      this.ButtonSyncNow.IsEnabled = sync.IsOn && sync.State != SyncState.Syncing;
      this.ListSyncPeers.ItemsSource = sync.PeerRows();
      // One message at a time: an error from Connect or turning on, then a sync problem, then the backup notice.
      string hint = sync.StatusHint;
      if (this.syncError != null) {
        SetMessage(this.PageItemSync, this.syncError, true);
      } else if (hint != null) {
        SetMessage(this.PageItemSync, hint, true);
      } else {
        SetMessage(this.PageItemSync, this.syncBackupNotice, false);
      }
    }
    #endregion SYNC

    // The window icon and the title bar's icon (the gear) and close glyph, in the window's icon set.
    private void ShowIcons() {
      this.Icon = GlyphIcon.Create(this.icons.Settings);
      this.TitleBar.Glyph = this.icons.Settings;
      this.TitleBar.CloseGlyph = this.icons.Times;
    }
  }
}
