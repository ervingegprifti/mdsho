using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

// Runs in the background with a tray icon; closing the main window hides it instead of exiting.
// https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.notifyicon
// https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.closing

namespace MDSHO
{
  /// <summary>
  /// Interaction logic for App.xaml
  /// </summary>
  public partial class App : Application {
    private System.Windows.Forms.NotifyIcon notifyIcon;
    private bool exitApplication;
    private IHost host;
    private WindowFactory windows;

    /// <summary>Connects the WPF-free view models to WPF (command requery, message boxes) once per process.</summary>
    static App() {
      WpfBridge.Connect();
    }

    /// <summary>
    /// The application datacontext.
    /// </summary>
    public AppViewModel DataContext { get; set; }

    /// <summary>
    /// False only in the test host: WPF raises OnStartup as soon as the dispatcher runs, even without Application.Run, and
    /// the real startup must never run inside the tests (it would rename and open the real app data and replace the test services).
    /// </summary>
    public static bool StartupEnabled { get; set; } = true;

    /// <summary>Connects the windows that edit a button: Run Command, Comment, Note, Edit snippet and Edit hotkey.</summary>
    public static void ConnectEditors() {
      // New run commands and "Edit run command..." open the Run Command window.
      ShortcutViewModel.OpenRunCommandEditor = RunCommandWindow.ShowFor;
      ShortcutViewModel.OpenCommentEditor = TextEditWindow.ShowCommentFor;
      ShortcutViewModel.OpenNoteEditor = TextEditWindow.ShowNoteFor;
      ShortcutViewModel.ToggleNoteEditor = TextEditWindow.ToggleNoteFor;
      // Deleting a note (or its group or panel) closes its open note window.
      ShortcutViewModel.NotesDeleted = TextEditWindow.CloseNotesOf;
      // "Edit snippet..." and an empty snippet open the Edit snippet window.
      ShortcutViewModel.OpenSnippetEditor = TextEditWindow.ShowSnippetFor;
      // New hotkeys, "Edit hotkey..." and a hotkey without keys or app open the Edit hotkey window.
      ShortcutViewModel.OpenHotkeyEditor = HotkeyWindow.ShowFor;
    }

    /// <summary>Starts MDSHO: makes sure only one copy runs, upgrades the database, opens every saved window and creates the tray icon.</summary>
    protected override void OnStartup(StartupEventArgs e) {
      base.OnStartup(e);
      if (!StartupEnabled) {
        return;
      }
      try {
        // The sync lab (developers only, never in the MSIX package): --profile runs a copy with its own data folder,
        // mutex, device name and title. Read before anything touches the data folder.
        Common.LabOptions.Current = Common.LabOptions.Parse(e.Args, new Infrastructure.PackageIdentity().IsPackaged);

        // Events
        UnhandledExceptionsEvents();

        // Dialogs before the data opens follow Windows' app mode (the saved Window theme is applied after it opens).
        ApplyThemeBeforeData(new Infrastructure.WindowsAppMode());

        if (!AcquireSingleInstance()) {
          AppMessages.AlreadyRunning();
          Application.Current.Shutdown();
          return;
        }

        // Data saved under the names used before 1.1.2 (MDSHO.sqlite3, MDSHOShortcuts) gets the new names first: before
        // the logger looks for the app data folder (that creates the new shortcuts folder) and before the database opens.
        Data.DataNamesReport renamedData = Data.DataNamesUpgrade.RenameOldNamesInAppDataFolder();

        // The composition root: the host owns the services and the log file.
        this.host = AppHost.Build(CreateFileLogger());
        AppHost.UseServices(this.host.Services);
        this.windows = this.host.Services.GetRequiredService<WindowFactory>();
        LogStartup();
        if (this.singleInstance.WaitedForClosing) {
          Common.AppLog.Information("Started after waiting for the last MDSHO to finish closing");
        }
        renamedData.WriteToLog();

        if (!DatabaseUpdate()) {
          // The database was created by a newer MDSHO (the user was told to update), or it can't be opened and the user
          // chose Exit. Exit without touching the data.
          Application.Current.Shutdown();
          return;
        }

        DeleteUnusedNoteImages();
        ConnectEditors();
        // snippets paste into the window the user was in before MDSHO.
        AppServices.Current.ForegroundWindows.Start();

        // Get the data context for the application.
        this.DataContext = this.host.Services.GetRequiredService<AppViewModel>();

        // The sync service before the panels open: their sync dot and the backups use this one from the start.
        CreateSync();

        // MDSHO's own windows and menus follow the Window theme setting (Same as Windows, Light or Dark).
        StartWindowTheme();

        SetWindows();

        // Note windows that were open come back where they were; at exit (also when Windows shuts down or restarts)
        // unsaved typing in them is saved and they stay marked as open. Then changed data is backed up.
        TextEditWindow.ReopenOpenNotes(this.DataContext);
        this.DataContext.OpenFirstStartNote();
        this.SessionEnding += (s, args) => SessionEnds();

        this.MainWindow = this.windows.Main();
        MainWindow.Closing += MainWindow_Closing;
        Current.ShutdownMode = ShutdownMode.OnMainWindowClose;

        this.notifyIcon = new System.Windows.Forms.NotifyIcon();
        this.notifyIcon.DoubleClick += (s, args) => ShowAboutWindow();
        this.notifyIcon.Icon = MDSHO.Properties.Resources.logo;
        if (Common.LabOptions.Current.IsLab) {
          this.notifyIcon.Text = Common.AppConstants.ApplicationName + Common.LabOptions.Current.TitleSuffix;
        }
        this.notifyIcon.Visible = true;

        StartBringPanelsToFront();
        StartScreenSetups();
        StartBackups();
        StartSync();
        DeleteUnusedShortcutFiles();
        StartWhatsNew();
        StartReviewPrompt();
        CreateContextMenu();
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }


    #region GLOBAL EXCEPTION HANDLING
    // https://learn.microsoft.com/en-us/dotnet/api/system.appdomain.unhandledexception
    // https://learn.microsoft.com/en-us/dotnet/api/system.windows.application.dispatcherunhandledexception
    // https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.taskscheduler.unobservedtaskexception
    private void UnhandledExceptionsEvents() {
      AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
      // Only one UI-thread handler: Dispatcher.UnhandledException and Application.DispatcherUnhandledException fire for the same exception.
      Application.Current.DispatcherUnhandledException += Current_DispatcherUnhandledException;
      TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
    }
    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e) {
      try {
        LogUnhandledException("AppDomain.CurrentDomain.UnhandledException", e.ExceptionObject as Exception ?? new Exception(Convert.ToString(e.ExceptionObject)));
      } finally {
        if (e.IsTerminating) {
          // The process is about to end: write what is buffered.
          Common.AppLog.CloseAndFlush();
        }
      }
    }
    private void Current_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e) {
      LogUnhandledException("Application.Current.DispatcherUnhandledException", e.Exception);
      e.Handled = true;
    }
    private void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e) {
      LogUnhandledException("TaskScheduler.UnobservedTaskException", e.Exception);
      e.SetObserved();
    }
    private void LogUnhandledException(string source, Exception exception) {
      // Logs the source and the exception, then shows "Something went wrong." with the exception's message.
      ErrorDialog.ShowUnhandled(source, exception);
    }
    #endregion GLOBAL EXCEPTION HANDLING

    /// <summary>
    /// Creates the logger of the log files in the app data folder's logs folder (the folder "Browse app data" opens) and
    /// sends AppLog to it. Never stops startup: without a logs folder MDSHO runs without file logging (returns null).
    /// </summary>
    private static Serilog.Core.Logger CreateFileLogger() {
      try {
        Common.IPackageIdentity package = new Infrastructure.PackageIdentity();
        string appDataFolder = new Infrastructure.AppDataLocator(package).Locate();
        Serilog.Core.Logger logger = Infrastructure.Logging.AppLogging.CreateFileLogger(appDataFolder, folder => System.IO.Directory.CreateDirectory(folder));
        if (logger != null) {
          Common.AppLog.Writer = new Infrastructure.Logging.SerilogAppLogWriter(logger);
        }
        return logger;
      } catch (Exception ex) {
        Debug.WriteLine(ex);
        return null;
      }
    }

    /// <summary>Writes the startup line: what is running and where its data is.</summary>
    private static void LogStartup() {
      try {
        string appDataFolder = AppServices.Current.AppData.Locate();
        Infrastructure.Logging.AppLogging.LogStartup(typeof(App).Assembly.GetName().Version.ToString(), Environment.OSVersion.VersionString,
          Environment.Is64BitProcess, AppServices.Current.Package.IsPackaged, appDataFolder);
      } catch (Exception ex) {
        Debug.WriteLine(ex);
      }
    }


    /// <summary>
    /// Upgrades the database. Returns false when startup must stop: the database is newer than this app, or it can't be
    /// opened and the user chose Exit. When it can't be opened, the user can restore the latest backup or start with
    /// empty data instead; the old file is kept either way.
    /// </summary>
    private bool DatabaseUpdate() {
      try {
        bool started = DatabaseStartup.TryUpgrade(
          () => {
            // The first start of a new MDSHO version backs up the data first, before any database upgrade (never stops startup).
            AppServices.Current.Backups.BackUpOnVersionChange();
            this.host.Services.GetRequiredService<Core.IDataStore>().Upgrade();
            // Stored paths of dropped .lnk/.url files still pointing into the old shortcuts folder.
            Data.DataNamesUpgrade.FixShortcutTargetsInAppDataFolder();
          },
          AppMessages.StartupWarning,
          AppMessages.AskDatabaseRecovery,
          () => AppServices.Current.Backups.LatestBackup());
        if (started) {
          RememberVersion(AppServices.Current.Backups, AppServices.Current.WhatsNew);
        }
        return started;
      } catch (Exception ex) {
        // Without a working database nothing else can run.
        ErrorDialog.ShowDialog(ex);
        return false;
      }
    }

    /// <summary>After the database opened: keeps the version MDSHO was updated from for What's new, then saves this one as the last one run.</summary>
    public static void RememberVersion(BackupService backups, WhatsNewPrompt whatsNew) {
      whatsNew.RecordUpdate(backups.LastAppVersion);
      // So the next start knows the version it updates from.
      backups.RememberAppVersion();
    }

    private void SetWindows() {
      try {
        foreach (PanelViewModel panel in DataContext.Panels) {
          PanelView windowView = this.windows.Panel(panel);
          windowView.Show();
          // Create the PanelView clones for this PanelView if any.
          foreach (PanelViewModel clone in panel.Clones) {
            PanelView cloneView = this.windows.Panel(clone);
            cloneView.Show();
          }
        }
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }

    private void MainWindow_Closing(object sender, CancelEventArgs e) {
      try {
        if (!exitApplication) {
          e.Cancel = true;
          // A hidden window can be shown again, a closed one not.
          MainWindow.Hide();
        }
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }


    #region BRING PANELS TO FRONT
    /// <summary>Connects "Bring panels to front" to these panels, and sends them back when a button opens something.</summary>
    public static void ConnectPanelsToFront(Common.PanelsToFront panels) {
      AppServices.Current.PanelsToFront = panels;
      ShortcutViewModel.Opened = () => {
        try {
          panels.ButtonOpened();
        } catch (Exception ex) {
          ErrorDialog.ShowDialog(ex);
        }
      };
    }

    /// <summary>Brings the panels to front, or sends them back.</summary>
    public static void BringPanelsToFront() {
      try {
        AppServices.Current.PanelsToFront?.Toggle();
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
      // The user looks at the panels: anything new from the other PCs?
      if (AppServices.Current.PanelsToFront?.IsInFront == true) {
        CheckSyncForChanges("bring to front");
      }
    }

    /// <summary>
    /// Before the data opens: the Window theme choice is saved in the database, which can't be read yet (another MDSHO
    /// holds it, or it needs an upgrade or a recovery). Dialogs shown until then (already running, database recovery)
    /// follow Windows' app mode, like Same as Windows; <see cref="StartWindowTheme"/> applies the saved choice later.
    /// </summary>
    public static void ApplyThemeBeforeData(Common.IWindowsAppMode windows) {
      try {
        Helpers.WindowThemes.Apply(WindowThemeSetting.Resolve(WindowThemeChoice.SameAsWindows, windows.AppsUseLightTheme()));
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "The window theme could not be applied before the data opened");
      }
    }

    /// <summary>At startup: applies the window theme and follows the setting and Windows' app mode.</summary>
    private static void StartWindowTheme() {
      try {
        Helpers.WindowThemes.Follow(AppServices.Current.WindowTheme);
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "The window theme could not be applied");
      }
    }

    /// <summary>At startup: connects "Bring panels to front" and registers the shortcut.</summary>
    private void StartBringPanelsToFront() {
      try {
        Common.PanelsToFront panels = new Common.PanelsToFront(new WpfPanelWindows());
        ConnectPanelsToFront(panels);
        // Switching to another app ends "in front".
        this.Deactivated += (s, args) => panels.AppDeactivated();
        BringToFrontShortcut shortcut = AppServices.Current.BringToFront;
        shortcut.Pressed += BringPanelsToFront;
        shortcut.Start();
      } catch (Exception ex) {
        // Never stop startup for the shortcut.
        Common.AppLog.Error(ex, "Bring panels to front could not be started");
      }
    }
    #endregion BRING PANELS TO FRONT

    /// <summary>On the way out: backs up when the data changed since the last backup. Never throws.</summary>
    public static void BackUpOnExit() {
      try {
        AppServices.Current.Backups.RunOnExit();
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "The backup on exit failed");
      }
    }

    /// <summary>At startup: checks for a due backup now and then every hour.</summary>
    private static void StartBackups() {
      try {
        AppServices.Current.Backups.Start();
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "Automatic backups could not be started");
      }
    }

    /// <summary>
    /// At startup, once the data is open: makes the sync service (it doesn't sync yet; <see cref="StartSync"/> does).
    /// Rounds run in the background; changes they bring show in the open panels and text windows at once. A window with
    /// unsaved typing is never changed under the user: its button waits.
    /// </summary>
    private void CreateSync() {
      try {
        System.Windows.Threading.Dispatcher ui = this.Dispatcher;
        AppServices.Current.Sync = new SyncService(TimeProvider.System, Data.DataExporter.AppVersion(), new DispatcherOneShotTimer(),
          action => Task.Run(action), AppServices.Current.Backups,
          () => ui.Invoke(() => TextEditWindow.UnsavedTextShortcutIds()),
          result => ui.BeginInvoke(new Action(() => ShowSyncedChanges(result))),
          (path, target) => ui.BeginInvoke(new Action(() => FixSyncedLink(path, target))),
          // Panels from other PCs open in the centre of the primary screen, like New panel (read on the round's thread).
          newPanelPlace: () => SyncService.CentreOf(AppServices.Current.Screens.PrimaryScreen()));
        // Other PCs' changes in a sync folder start a round; Google Drive and OneDrive are checked on wake and unlock.
        AppServices.Current.Sync.FolderWatcher = new SyncFolderWatcher();
        // A retry after a problem waits on a timer of its own, so it never replaces the short wait after a change.
        AppServices.Current.Sync.RetryTimer = new DispatcherOneShotTimer();
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "Sync could not be set up");
      }
    }

    /// <summary>At startup: sync with the other PCs when it is on, then on every change.</summary>
    private void StartSync() {
      try {
        Microsoft.Win32.SystemEvents.PowerModeChanged += SyncOnResume;
        Microsoft.Win32.SystemEvents.SessionSwitch += SyncOnUnlock;
        Common.LabOptions lab = Common.LabOptions.Current;
        if (lab.SyncEvery != null) {
          AppServices.Current.Sync.ChangeDelay = lab.SyncEvery.Value;
        }
        if (lab.SyncFolder != null && !(AppServices.Current.Sync.IsOn && string.Equals(Data.SyncSettings.Folder, lab.SyncFolder, StringComparison.OrdinalIgnoreCase))) {
          // A lab profile started with --sync-folder turns sync on to it, the way Settings does (with the backup first).
          System.IO.Directory.CreateDirectory(lab.SyncFolder);
          SyncJoin join = AppServices.Current.Sync.TurnOn(lab.SyncFolder);
          if (!join.Ok) {
            Common.AppLog.Warning(null, "The lab could not turn sync on: {Error}", join.Error);
          }
        }
        AppServices.Current.Sync.Start();
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "Sync could not be started");
      }
    }

    // Changes from other PCs: panels open, close or show their new look and buttons.
    private void ShowSyncedChanges(Data.SyncResult result) {
      if (this.exiting) {
        // They show at the next start: no panel may open while MDSHO closes.
        return;
      }
      try {
        this.DataContext.ApplySync(result, window => {
          PanelView view = this.windows.Panel(window);
          view.Show();
        }, window => window.CloseThisWindow(null));
        // Open note, comment and snippet windows with nothing typed since their last save show the new text.
        TextEditWindow.ShowSyncedTexts();
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "Changes from other PCs could not be shown");
      }
    }

    // A shortcut file from another PC points at the target on this PC (the user folder may differ).
    private static void FixSyncedLink(string path, string target) {
      try {
        AppServices.Current.LinkWriter.CreateLnk(path, target, Common.Paths.GetShortcutsPath());
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "A synced shortcut file could not be updated: {Path}", path);
      }
    }

    // The PC woke from sleep: anything new from the other PCs?
    private static void SyncOnResume(object sender, Microsoft.Win32.PowerModeChangedEventArgs e) {
      if (e.Mode == Microsoft.Win32.PowerModes.Resume) {
        CheckSyncForChanges("wake");
      }
    }

    // The user unlocked Windows: anything new from the other PCs?
    private static void SyncOnUnlock(object sender, Microsoft.Win32.SessionSwitchEventArgs e) {
      if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) {
        CheckSyncForChanges("unlock");
      }
    }

    private static void CheckSyncForChanges(string why) {
      try {
        AppServices.Current.Sync.CheckForChanges(why);
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "The check for sync changes failed");
      }
    }

    /// <summary>
    /// On the way out: sends the last changes when sync is on and there are any (<paramref name="sending"/> is called
    /// then). <paramref name="open"/>: the buttons with unsaved typing, or null to read them. Never throws.
    /// </summary>
    public static void SyncOnExit(Action sending = null, ISet<long> open = null) {
      try {
        Microsoft.Win32.SystemEvents.PowerModeChanged -= SyncOnResume;
        Microsoft.Win32.SystemEvents.SessionSwitch -= SyncOnUnlock;
        AppServices.Current.Sync.Stop();
        AppServices.Current.Sync.RunOnExit(sending, open);
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "The sync on exit failed");
      }
    }

    /// <summary>At startup: deletes shortcut files left behind when they were in use at delete time.</summary>
    /// <summary>At start-up, before any window: deletes the images no note or text history shows.</summary>
    public static void DeleteUnusedNoteImages() {
      try {
        int deleted = Data.DataStore.NoteImages.DeleteUnused();
        if (deleted > 0) {
          Common.AppLog.Information("Deleted {Count} images no note shows", deleted);
        }
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "Unused note images could not be deleted");
      }
    }

    private static void DeleteUnusedShortcutFiles() {
      try {
        ShortcutFileService.DeleteUnusedFiles();
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "Unused shortcut files could not be deleted");
      }
    }

    /// <summary>At startup, before the review prompt: a few seconds later, shows What's new when MDSHO was updated.</summary>
    private static void StartWhatsNew() {
      try {
        AppServices.Current.WhatsNew.Start();
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "What's new could not be started");
      }
    }

    /// <summary>At startup: counts today and, a minute later, may show the "Enjoying MDSHO?" prompt.</summary>
    private static void StartReviewPrompt() {
      try {
        AppServices.Current.Review.Start();
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "The review prompt could not be started");
      }
    }

    #region SCREEN SETUPS
    /// <summary>Every panel, clone and open note window.</summary>
    public static IList<IPlacedItem> PlacedItems(AppViewModel app) {
      List<IPlacedItem> items = new List<IPlacedItem>();
      if (app != null) {
        foreach (PanelViewModel panel in app.Panels) {
          items.Add(new PanelPlacedItem(panel));
          foreach (PanelViewModel clone in panel.Clones) {
            items.Add(new PanelPlacedItem(clone));
          }
        }
      }
      foreach (TextEditWindow note in TextEditWindow.OpenNoteWindows) {
        if (note.Shortcut != null && note.Shortcut.ID != 0) {
          items.Add(new NoteWindowPlacedItem(note));
        }
      }
      return items;
    }

    /// <summary>Saves the panel's place for the current screen setup.</summary>
    public static void RememberPlace(PanelViewModel window) {
      try {
        if (window != null) {
          AppServices.Current.ScreenSetups.Remember(new PanelPlacedItem(window));
        }
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "Could not save a place for the screen setup");
      }
    }

    /// <summary>At startup, after the windows open: applies the screen setup and listens for display changes.</summary>
    private void StartScreenSetups() {
      try {
        ScreenSetupTracker tracker = AppServices.Current.ScreenSetups;
        tracker.Items = () => PlacedItems(this.DataContext);
        tracker.Start();
        Common.IDisplayChangeWatcher watcher = AppServices.Current.DisplayChanges;
        // The event can come on another thread.
        watcher.Changed += () => this.Dispatcher.BeginInvoke(new Action(tracker.DisplayChanged));
        watcher.Start();
      } catch (Exception ex) {
        Common.AppLog.Error(ex, "Screen setups could not be started");
      }
    }

    public static void PutPanelsBack() {
      try {
        AppServices.Current.ScreenSetups.PutBack();
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }

    public static void ForgetOtherScreenSetups() {
      try {
        AppServices.Current.ScreenSetups.ForgetOthers();
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }

    private const string ScreenSetupListTag = "ScreenSetup";

    /// <summary>
    /// Fills the "Screen setups" submenu. Only the list part is replaced, so this can run from a click on one of its items.
    /// </summary>
    public static void FillScreenSetupsMenu(System.Windows.Forms.ToolStripMenuItem submenu, System.Windows.Forms.ToolStripItem putBack, System.Windows.Forms.ToolStripItem forget) {
      ScreenSetupTracker tracker = AppServices.Current.ScreenSetups;
      IList<KnownScreenSetup> setups;
      bool enabled;
      try {
        setups = tracker.KnownSetups();
        enabled = tracker.Enabled;
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "The screen setups could not be listed");
        setups = new List<KnownScreenSetup>();
        enabled = false;
      }
      foreach (System.Windows.Forms.ToolStripItem old in submenu.DropDownItems.Cast<System.Windows.Forms.ToolStripItem>().Where(i => Equals(i.Tag, ScreenSetupListTag)).ToList()) {
        submenu.DropDownItems.Remove(old);
        old.Dispose();
      }
      for (int i = 0; i < setups.Count; i++) {
        // Information only: clicking does nothing.
        submenu.DropDownItems.Insert(i, new System.Windows.Forms.ToolStripMenuItem(setups[i].Name) { Checked = setups[i].IsCurrent, Tag = ScreenSetupListTag });
      }
      putBack.Enabled = enabled;
      forget.Enabled = enabled && setups.Any(s => !s.IsCurrent);
    }

    private static System.Windows.Forms.ToolStripMenuItem CreateScreenSetupsMenu() {
      System.Windows.Forms.ToolStripMenuItem submenu = new System.Windows.Forms.ToolStripMenuItem("Screen setups");
      System.Windows.Forms.ToolStripMenuItem putBack = new System.Windows.Forms.ToolStripMenuItem("Put panels back for this setup");
      System.Windows.Forms.ToolStripMenuItem forget = new System.Windows.Forms.ToolStripMenuItem("Forget the other setups");
      Action fill = () => FillScreenSetupsMenu(submenu, putBack, forget);
      putBack.Click += (s, e) => PutPanelsBack();
      forget.Click += (s, e) => {
        ForgetOtherScreenSetups();
        fill();
      };
      submenu.DropDownItems.Add(new System.Windows.Forms.ToolStripSeparator());
      submenu.DropDownItems.Add(putBack);
      submenu.DropDownItems.Add(forget);
      fill();
      submenu.DropDownOpening += (s, e) => fill();
      return submenu;
    }
    #endregion SCREEN SETUPS

    #region CONTEXT MENU
    /// <summary>The icon set (solid or outline) of the first desktop window, which the tray menu and About from the tray follow; solid when there is no window.</summary>
    public static IconGlyphs FirstWindowIcons(AppViewModel appViewModel) {
      PanelViewModel first = appViewModel?.Panels.FirstOrDefault();
      return first?.Appearance?.Icons ?? new IconGlyphs(true);
    }
    /// <summary>The font icon of each tray menu item, by its text. Start with Windows has none: Windows draws its check mark in the icon spot.</summary>
    private static readonly (string Text, Func<IconGlyphs, string> Glyph, string Font)[] TrayIcons = {
      ("New panel", g => g.Plus, null),
      ("Bring panels to this screen", g => g.Desktop, null),
      ("Bring other windows to this screen", g => g.Desktop, null),
      ("Settings...", g => g.Settings, null),
      ("Browse app data", g => g.Folder, null),
      ("What's new", g => g.WhatsNew, IconGlyphs.WhatsNewFont),
      ("About", g => g.Info, null),
      ("Exit MDSHO", g => g.Times, null),
    };
    /// <summary>Draws the tray menu's icons again from <paramref name="icons"/> (solid or outline); items already showing the right glyph are left alone.</summary>
    public static void UpdateTrayIcons(System.Windows.Forms.ContextMenuStrip menu, IconGlyphs icons) {
      icons ??= new IconGlyphs(true);
      foreach ((string text, Func<IconGlyphs, string> glyphOf, string font) in TrayIcons) {
        System.Windows.Forms.ToolStripItem item = menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Single(i => i.Text == text);
        string glyph = glyphOf(icons);
        if (item.Image != null && Helpers.GlyphIcon.GlyphOf(item.Image) == glyph) {
          continue;
        }
        System.Drawing.Image old = item.Image;
        item.Image = Helpers.GlyphIcon.ToBitmap(glyph, menu.ImageScalingSize.Height, TrayIconColor(), font);
        old?.Dispose();
      }
    }
    /// <summary>The colour of the tray menu's icons: the Windows menu icon colour, or the dark theme's.</summary>
    private static System.Windows.Media.Color TrayIconColor() {
      return Helpers.WindowThemes.Current == WindowThemeKind.Dark ? Helpers.WindowThemes.MediaColor("Theme.MenuIcon") : Helpers.GlyphIcon.MenuColor;
    }
    /// <summary>Gives the tray menu the window theme in use, with its icons drawn again in the theme's colour.</summary>
    public static void ApplyThemeToTrayMenu(System.Windows.Forms.ContextMenuStrip menu, IconGlyphs icons) {
      Helpers.WindowThemes.ApplyTo(menu);
      foreach (System.Windows.Forms.ToolStripItem item in menu.Items) {
        System.Drawing.Image old = item.Image;
        if (old != null && Helpers.GlyphIcon.GlyphOf(old) != null) {
          item.Image = null;
          old.Dispose();
        }
      }
      UpdateTrayIcons(menu, icons);
    }
    /// <summary>The tray menu; its icons follow the first desktop window's solid/outline setting.</summary>
    public static System.Windows.Forms.ContextMenuStrip CreateTrayMenu(App app) {
      return CreateTrayMenu(app, () => FirstWindowIcons((Application.Current as App)?.DataContext));
    }
    /// <summary>
    /// Builds the tray menu. Static so tests can check its items without a running App; the click handlers use <paramref name="app"/>.
    /// <paramref name="icons"/> gives the icon set for the menu icons; it is asked again each time the menu opens.
    /// </summary>
    public static System.Windows.Forms.ContextMenuStrip CreateTrayMenu(App app, Func<IconGlyphs> icons) {
      System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
      // Bring panels to front, with the shortcut shown at the right.
      BringToFrontShortcut shortcut = AppServices.Current.BringToFront;
      System.Windows.Forms.ToolStripMenuItem bringToFrontMenuItem = new System.Windows.Forms.ToolStripMenuItem("Bring panels to front") { ShowShortcutKeys = true };
      bringToFrontMenuItem.Click += (s, e) => BringPanelsToFront();
      Action showShortcut = () => bringToFrontMenuItem.ShortcutKeyDisplayString = shortcut.MenuText;
      showShortcut();
      shortcut.Changed += showShortcut;
      menu.Disposed += (s, e) => shortcut.Changed -= showShortcut;
      menu.Opening += (s, e) => showShortcut();
      menu.Items.Add(bringToFrontMenuItem);
      menu.Items.Add("New panel").Click += (s, e) => app.NewPanel(null);
      menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
      // The tray only shows on the main taskbar, so "this screen" is the primary screen.
      menu.Items.Add("Bring panels to this screen").Click += (s, e) => BringPanelsToThisScreen(app?.DataContext, AppServices.Current.Screens.PrimaryScreen());
      menu.Items.Add("Bring other windows to this screen").Click += (s, e) => BringOtherWindows(AppServices.Current.Screens.PrimaryScreen());
      menu.Items.Add(CreateScreenSetupsMenu());
      menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
      menu.Items.Add("Settings...").Click += (s, e) => ShowSettings(app?.DataContext);
      Common.AutoStartController autoStartController = new Common.AutoStartController(AppServices.Current.AutoStart, AppMessages.AutoStart);
      System.Windows.Forms.ToolStripMenuItem autoStartMenuItem = new System.Windows.Forms.ToolStripMenuItem("Start with Windows") { CheckOnClick = false };
      autoStartMenuItem.Click += (s, e) => autoStartController.Toggle();
      menu.Opening += (s, e) => autoStartMenuItem.Checked = autoStartController.IsChecked();
      menu.Items.Add(autoStartMenuItem);
      menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
      menu.Items.Add("Browse app data").Click += (s, e) => BrowseAppData();
      menu.Items.Add("What's new").Click += (s, e) => AllUpdatesWindow.Open(icons());
      System.Windows.Forms.ToolStripItem aboutMenuItem = menu.Items.Add("About");
      aboutMenuItem.Click += (s, e) => app.ShowAboutWindow();
      menu.Items.Add("Restart MDSHO").Click += (s, e) => app.RestartMdsho(silent: false);
      menu.Items.Add("Exit MDSHO").Click += (s, e) => app.ExitMdsho(silent: false);
      UpdateTrayIcons(menu, icons());
      menu.Opening += (s, e) => UpdateTrayIcons(menu, icons());
      // The window theme: dark or the Windows look, now and whenever it changes, also for submenu items made on opening.
      Helpers.WindowThemes.ApplyTo(menu);
      foreach (System.Windows.Forms.ToolStripMenuItem submenu in menu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().Where(i => i.HasDropDown)) {
        submenu.DropDownOpening += (s, e) => Helpers.WindowThemes.ApplyTo(submenu.DropDown);
      }
      Action applyTheme = () => ApplyThemeToTrayMenu(menu, icons());
      Helpers.WindowThemes.Applied += applyTheme;
      menu.Disposed += (s, e) => Helpers.WindowThemes.Applied -= applyTheme;
      return menu;
    }
    /// <summary>
    /// Settings... in the tray: Settings for the panel used last, else the first panel. When Settings is open already it
    /// comes to the front instead.
    /// </summary>
    public static void ShowSettings(AppViewModel appViewModel) {
      try {
        Window open = PanelView.OpenSettings;
        if (open != null) {
          if (open.WindowState == WindowState.Minimized) {
            open.WindowState = WindowState.Normal;
          }
          open.Activate();
          return;
        }
        PanelView panel = PanelView.LastUsed;
        PanelViewModel first = appViewModel?.Panels.FirstOrDefault();
        if (panel == null && first != null) {
          panel = WindowLookup.GetViewFromViewModel(first) as PanelView;
        }
        panel ??= Application.Current?.Windows.OfType<PanelView>().FirstOrDefault(v => v.IsVisible);
        panel?.ShowSettingsWindow();
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }
    /// <summary>Opens Explorer on the folder that really holds the database and the shortcuts (the package's private folder when Windows redirected it).</summary>
    public static void BrowseAppData() {
      try {
        AppServices.Current.BrowseAppData();
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }
    private void CreateContextMenu() {
      try {
        this.notifyIcon.ContextMenuStrip = CreateTrayMenu(this);
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }
    /// <summary>Creates a new window (saved in the database) in the centre of the given screen, or of the primary screen when null, and shows it.</summary>
    public void NewPanel(Common.ScreenInfo screen) {
      try {
        AppViewModel appViewModel = ((App)Application.Current).DataContext;
        if (screen == null) {
          screen = AppServices.Current.Screens.PrimaryScreen();
        }
        string screenDeviceName = screen.DeviceName;
        // Screen.Bounds are physical pixels, the window values are DIPs: convert with that monitor's own scale.
        Common.ScreenPoint center = Common.ScreenGeometry.CenterNewWindow(screen);
        int centerLeft = (int)center.X;
        int centerTop = (int)center.Y;
        PanelViewModel panel = appViewModel.AddPanel(screenDeviceName, centerLeft, centerTop);
        PanelView windowView = this.windows.Panel(panel);
        windowView.Show();
        RememberPlace(panel);
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }
    /// <summary>
    /// Opens the About dialog. Its icon uses <paramref name="icons"/> (the set of the window whose title menu opened it),
    /// or the first window's set when null (opened from the tray).
    /// </summary>
    public void ShowAboutWindow(IconGlyphs icons = null) {
      try {
        AboutWindow aboutWindow = this.windows.About();
        aboutWindow.UseIcons(icons ?? FirstWindowIcons(this.DataContext));
        ModalClickFeedback.ShowDialog(aboutWindow);
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }
    /// <summary>
    /// Gathers every window and clone of <paramref name="appViewModel"/> to the middle of <paramref name="screen"/>, slightly
    /// offset from each other, then every open note, comment and snippet window.
    /// </summary>
    public static void BringPanelsToThisScreen(AppViewModel appViewModel, Common.ScreenInfo screen) {
      try {
        if (screen == null) {
          return;
        }
        if (appViewModel != null) {
          BringPanels(appViewModel, screen);
        }
        TextEditWindow.BringAllTo(screen);
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }
    private static void BringPanels(AppViewModel appViewModel, Common.ScreenInfo screen) {
      foreach (PanelViewModel panel in appViewModel.Panels) {
        RestoreWindowState(panel);
        foreach (PanelViewModel clone in panel.Clones) {
          RestoreWindowState(clone);
        }
      }
      appViewModel.BringPanels(screen);
      foreach (PanelViewModel panel in appViewModel.Panels) {
        RememberPlace(panel);
        foreach (PanelViewModel clone in panel.Clones) {
          RememberPlace(clone);
        }
      }
    }
    /// <summary>
    /// Moves every normal window of another app, lost or not, to <paramref name="screen"/>, then says how many moved and
    /// how many Windows refused.
    /// </summary>
    public static void BringOtherWindows(Common.ScreenInfo screen) {
      try {
        if (screen == null) {
          return;
        }
        AppServices services = AppServices.Current;
        Common.BringWindowsResult result = Common.BringWindows.Bring(services.OtherWindows, screen);
        Common.AppLog.Information("Bring other windows moved {Moved} windows and skipped {Skipped}", result.Moved, result.Skipped);
        Dialogs.ShowMessage(result.Message, "Bring other windows to this screen");
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }
    /// <summary>A minimized or maximized window goes back to normal, so the position Bring MDSHO windows gives it shows.</summary>
    private static void RestoreWindowState(PanelViewModel panel) {
      Window window = WindowLookup.GetViewFromViewModel(panel);
      if (window != null) {
        window.WindowState = WindowState.Normal;
      }
    }
    /// <summary>
    /// Exit the application.
    /// </summary>
    /// <param name="silent">If true then do not disturb the user with the confirmation question.</param>
    public void ExitMdsho(bool silent) {
      try {
        if (silent) {
          ExitMdsho();
        } else {
          if (AppMessages.ConfirmExit()) {
            ExitMdsho();
          }
        }
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }

    /// <summary>
    /// Restart the application.
    /// </summary>
    /// <param name="silent">If true then do not disturb the user with the confirmation question.</param>
    public void RestartMdsho(bool silent) {
      try {
        if (silent || AppMessages.ConfirmRestart()) {
          RestartApplication();
        }
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }
    #endregion CONTEXT MENU

    #region EXPORT / RESTORE
    private bool restartAfterExit;

    /// <summary>
    /// Export... (Settings > Backups): asks for a zip file, over <paramref name="owner"/> when given, and exports all MDSHO
    /// data (windows, clones, shortcuts and shortcut files) to it.
    /// </summary>
    public void ExportData(Window owner = null) {
      try {
        Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog {
          Title = "Export MDSHO data",
          Filter = "MDSHO export (*.zip)|*.zip",
          DefaultExt = ".zip",
          AddExtension = true,
          FileName = DataExporter.DefaultFileName(Environment.MachineName, DateTime.Now)
        };
        if ((owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog()) != true) {
          return;
        }
        ExportManifest manifest = DataExporter.Export(dialog.FileName);
        string message = "Exported " + manifest.Counts.Windows + " windows, " + manifest.Counts.Clones + " clones and " + manifest.Counts.Shortcuts + " shortcuts to:\n" + dialog.FileName;
        if (manifest.MissingFiles.Count > 0) {
          message += "\n\n" + manifest.MissingFiles.Count + " shortcut file(s) did not exist and were not included.";
        }
        AppMessages.ExportDone(message);
      } catch (Exception ex) {
        ErrorDialog.ShowDialog("The data could not be exported.", ex);
      }
    }

    /// <summary>Shows the Restore window modally. Tests replace it so no modal window blocks them.</summary>
    public static Func<Window, bool?> ShowRestoreDialog = w => ModalClickFeedback.ShowDialog(w);

    /// <summary>
    /// Restore... (Settings > Backups): the Restore window over <paramref name="owner"/>, listing this PC's backups and,
    /// when sync is on, every PC's backups in the sync place. A restore replaces this PC's data and restarts MDSHO.
    /// </summary>
    public static void ShowRestoreWindow(Window owner) {
      try {
        RestoreWindow window = new RestoreWindow(AppServices.Current.Backups);
        if (owner != null && owner.IsVisible) {
          window.Owner = owner;
          window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        } else {
          window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        ShowRestoreDialog(window);
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
      }
    }

    /// <summary>
    /// Replaces this PC's data with the zip (a backup or an export): checks it, asks once, saves the open notes, makes a
    /// backup of the current data, imports and restarts MDSHO. Returns true when MDSHO restarts, false when the user said
    /// no or the file could not be restored (an error was shown and nothing was changed).
    /// </summary>
    public bool RestoreFrom(string zip, Window owner) {
      try {
        ExportManifest manifest;
        try {
          manifest = DataImporter.Inspect(zip);
        } catch (DataPortabilityException ex) {
          ErrorDialog.ShowDialog(ex.Message, ex);
          return false;
        }
        if (!AppMessages.ConfirmRestore(owner, RestoreQuestion.Text(manifest, TimeZoneInfo.Local))) {
          return false;
        }
        ImportResult result;
        try {
          // Typing and places of open notes first, so the backup made before the restore has them. The note windows close
          // after it, so typing that can't be saved would be lost: ask first.
          IReadOnlyList<string> unsaved = TextEditWindow.SaveOpenNotes();
          if (unsaved.Count > 0 && !AppMessages.ConfirmRestoreOverUnsavedNotes(owner, TextEditWindow.UnsavedNotesMessage(unsaved))) {
            return false;
          }
          result = DataImporter.Import(zip, ImportMode.Replace);
        } catch (DataPortabilityException ex) {
          ErrorDialog.ShowDialog(ex.Message, ex);
          return false;
        } catch (ImportFilesNotRestoredException ex) {
          // Rolled back, but the old shortcut files are not back in place: the message says where they are.
          ErrorDialog.ShowDialog(ex.Message, ex);
          return false;
        } catch (Exception ex) {
          // A failed import rolls back the database and puts the shortcut files back, so this is true.
          ErrorDialog.ShowDialog("The data could not be restored. Nothing was changed.", ex);
          return false;
        }
        Common.AppLog.Information("Data restored from {File}", System.IO.Path.GetFileName(zip));
        // The open note windows belong to the old data: close them without saving over the restored data.
        TextEditWindow.ForgetOpenNotes();
        string done = "The data was restored.";
        // The restored shortcut: another app may hold its keys on this PC.
        Common.Hotkey refused = AppServices.Current.BringToFront.ApplyImported();
        if (refused != null) {
          done += "\n\n" + BringToFrontShortcut.ImportedInUseMessage(refused);
        }
        if (result.BackupPath != null) {
          done += "\nYour previous data was saved to:\n" + result.BackupPath;
        }
        done += "\n\nMDSHO will now restart to load the restored data.";
        AppMessages.RestoreDone(owner, done);
        RestartApplication();
        return true;
      } catch (Exception ex) {
        ErrorDialog.ShowDialog(ex);
        return false;
      }
    }

    /// <summary>Exits and starts the same program again once this instance has released the single instance mutex (see OnExit).</summary>
    private void RestartApplication() {
      this.restartAfterExit = true;
      ExitMdshoCore(restarting: true);
    }
    #endregion EXPORT / RESTORE


    // Every note is saved on its own; if some can't be saved, asks before exiting (No keeps MDSHO running). Then each
    // step runs on its own, so one that fails never stops MDSHO from exiting.
    private void ExitMdsho() {
      ExitMdshoCore(restarting: false);
    }

    // The last steps, once exit has begun: null before.
    private ExitSteps exitSteps;
    // True from the moment MDSHO really exits (the question about notes was answered).
    private bool exiting;
    private Stopwatch exitTime;

    // The backup first: it is quick, stays on this PC and matters most when Windows leaves little time. Both run off the
    // window's thread at Exit, so what they need from the windows is read here.
    private static ExitSteps NewExitSteps() {
      ISet<long> open = TextEditWindow.UnsavedTextShortcutIds();
      return new ExitSteps()
        .Add("backup", "Backing up", say => BackUpOnExit())
        .Add("sync", null, say => SyncOnExit(() => say("Sending your last changes"), open));
    }

    // Windows is signing out or shutting down: everything here, before this returns.
    private void SessionEnds() {
      if (this.exitSteps != null) {
        // Exit was chosen already: its last steps finish first.
        if (!this.exitSteps.Wait(TimeSpan.FromSeconds(10))) {
          Common.AppLog.Warning(null, "Windows signed out before exit was finished");
        }
        return;
      }
      this.exitTime = Stopwatch.StartNew();
      this.exiting = true;
      Common.AppLog.Information("Exit started: Windows is signing out");
      // There is no time to ask, so notes that can't be saved are only logged.
      IReadOnlyList<string> unsaved = TextEditWindow.SaveOpenNotesForExit();
      if (unsaved.Count > 0) {
        Common.AppLog.Warning(null, "Notes not saved when Windows signed out: {Count}", unsaved.Count);
      }
      this.exitSteps = NewExitSteps();
      this.exitSteps.Run();
    }

    private void ExitMdshoCore(bool restarting) {
      if (this.exiting) {
        return;
      }
      this.exitTime = Stopwatch.StartNew();
      IReadOnlyList<string> unsaved = TextEditWindow.SaveOpenNotesForExit();
      if (unsaved.Count > 0) {
        string question = TextEditWindow.UnsavedNotesMessage(unsaved) + "\n\n" +
          (restarting ? "Restart anyway? What you typed in them since the last save will be lost."
                      : "Exit anyway? What you typed in them since the last save will be lost.");
        bool proceed = restarting ? AppMessages.ConfirmRestartOverUnsavedNotes(question) : AppMessages.ConfirmExitOverUnsavedNotes(question);
        if (!proceed) {
          TextEditWindow.IsExiting = false;
          this.restartAfterExit = false;
          return;
        }
        // Not the time the question was open.
        this.exitTime.Restart();
      }
      this.exiting = true;
      Common.AppLog.Information(restarting ? "Exit started: MDSHO restarts" : "Exit started");
      // MDSHO started again from here on waits for this one.
      this.singleInstance?.TellClosing();
      // Nothing may open or move a window from now on.
      StopWindowServices();
      ExitFlow.HideWindows(Windows.OfType<Window>());
      try {
        this.notifyIcon?.Dispose();
      } catch (Exception ex) {
        Common.AppLog.Warning(ex, "The tray icon could not be removed");
      }
      this.notifyIcon = null;
      Common.AppLog.Information("The windows were gone after {Ms} ms", this.exitTime.ElapsedMilliseconds);
      this.exitSteps = NewExitSteps();
      new ExitFlow(this.exitSteps, new DispatcherOneShotTimer(), new DispatcherOneShotTimer(), action => Task.Run(action),
        action => this.Dispatcher.BeginInvoke(action), () => {
          this.exitApplication = true;
          MainWindow.Close();
        }).Start();
    }

    // The hotkey, screen changes and prompts; also at the end (OnExit), when Windows signs out or startup stopped early.
    private static void StopWindowServices() {
      foreach (Action stop in new Action[] {
        () => AppServices.Current.BringToFront.Dispose(),
        () => AppServices.Current.DisplayChanges.Dispose(),
        () => AppServices.Current.Review.Stop(),
        () => AppServices.Current.WhatsNew.Stop(),
      }) {
        try {
          stop();
        } catch (Exception ex) {
          Debug.WriteLine(ex);
        }
      }
    }

    #region SINGLE INSTANCE
    // One instance per user session and per database (Debug and Release use different databases), regardless of the version.
#if DEBUG
    private const string SingleInstanceMutexName = @"Local\MDSHO-Debug-6F1C2A4E-8B3D-4E5F-9A7B-2C4D6E8F0A1B";
#else
    private const string SingleInstanceMutexName = @"Local\MDSHO-3E9B7D21-5C4A-4F86-B1D0-7A2E9C5F8B63";
#endif
    // A little longer than an exit can take.
    private static readonly TimeSpan WaitForClosing = ExitFlow.GiveUpAfter + TimeSpan.FromSeconds(5);
    private Common.SingleInstance singleInstance;

    /// <summary>
    /// Takes the single instance lock, held until OnExit. False when another MDSHO runs; one that is closing is waited for.
    /// </summary>
    private bool AcquireSingleInstance() {
      // A sync lab profile has its own lock, so it runs beside the normal MDSHO and the other profiles.
      this.singleInstance = new Common.SingleInstance(Common.LabOptions.Current.MutexName(SingleInstanceMutexName));
      return this.singleInstance.Acquire(WaitForClosing);
    }

    /// <summary>Releases the single instance lock and, after an import or a Restart, starts MDSHO again.</summary>
    protected override void OnExit(ExitEventArgs e) {
      string how = this.restartAfterExit ? "MDSHO exited and restarts" : "MDSHO exited";
      if (this.exitTime == null) {
        Common.AppLog.Information(how);
      } else {
        Common.AppLog.Information(how + " after {Ms} ms", this.exitTime.ElapsedMilliseconds);
      }
      // Close the log file before a restarted MDSHO opens it, then dispose the host (and the services it owns).
      Common.AppLog.CloseAndFlush();
      Common.IShellLauncher shell = AppServices.Current.Shell;
      Common.IPackageIdentity package = AppServices.Current.Package;
      StopWindowServices();
      try {
        AppServices.Current.Backups.Stop();
      } catch (Exception ex) {
        Debug.WriteLine(ex);
      }
      try {
        AppServices.Current.Sync.Stop();
      } catch (Exception ex) {
        Debug.WriteLine(ex);
      }
      try {
        this.host?.Dispose();
      } catch (Exception ex) {
        Debug.WriteLine(ex);
      }
      this.host = null;
      this.singleInstance?.Dispose();
      this.singleInstance = null;
      if (this.restartAfterExit) {
        this.restartAfterExit = false;
        try {
          string family = package.FamilyName;
          Common.RestartCommand command = Common.RestartCommand.Build(family != null, family, Environment.ProcessPath, Common.LabOptions.Current.CommandLine);
          if (command != null) {
            shell.Run(command.FileName, command.Arguments);
          }
        } catch (Exception ex) {
          Debug.WriteLine(ex);
        }
      }
      base.OnExit(e);
    }
    #endregion SINGLE INSTANCE

  }

}
