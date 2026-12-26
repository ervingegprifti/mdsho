---
title: Architecture
permalink: /architecture/
---

# Architecture

MDSHO is a WPF desktop app for Windows, written in C# on .NET 10 (x64). It ships only as an MSIX package. This page
describes how the source code is organised and where the app keeps its data.

## Projects

The solution is `MDSHO.slnx` at the repository root. The projects are:

| Project | Folder | What it contains |
|---|---|---|
| MDSHO.Common | `src/MDSHO.Common` | Shared helpers with no data access: app constants, data folder paths, screen geometry (with its own `ScreenRect`/`ScreenPoint`), `#AARRGGBB` colour text, Microsoft Store links, start-with-Windows logic, and the interfaces of the Windows services (`PlatformServices.cs`). Plain .NET, no WPF. |
| MDSHO.Core | `src/MDSHO.Core` | The data model (`Panel`, `PanelClone`, `Shortcut`), the repository and transaction interfaces, and run-command logic such as group values. Plain .NET, no WPF and no SQLite. |
| MDSHO.Data | `src/MDSHO.Data` | SQLite storage: Dapper repositories, the transaction scope, schema creation and upgrades, export and import. Plain .NET. |
| MDSHO.Infrastructure | `src/MDSHO.Infrastructure` | The Windows services behind those interfaces, with no UI: starting processes, links and Explorer, `.lnk`/`.url` files, package identity and the app data folder, the Start with Windows task, monitors and DPI, the clipboard, the Microsoft Store launcher, and the log file set-up. |
| MDSHO.ViewModels | `src/MDSHO.ViewModels` | View models for the panels, clones and buttons, and the services that make and delete shortcut files. Built on CommunityToolkit.Mvvm. Plain .NET (`net10.0`) with no WPF types: see [View models without WPF](#view-models-without-wpf). |
| MDSHO.App | `src/MDSHO.App` | The WPF executable (`MDSHO.exe`): the composition root, windows, XAML, converters, the drag and drop handler, styles, icons, tray menu and dialogs. |
| MDSHO.Package | `src/MDSHO.Package` | The MSIX packaging project (`.wapproj`) with the manifest and Store images. Built with Visual Studio only. |
| MDSHO.Tests | `tests/MDSHO.Tests` | xUnit tests for all of the above, including tests that open the real windows off screen. |

`MDSHO.Cli.slnf` is a solution filter with every project except MDSHO.Package, for building and testing with the
`dotnet` command line. See [Building MDSHO](building.md).

Other folders and files at the repository root:

| Path | What it contains |
|---|---|
| `assets/Font` | The MDSHOFont icon font and the SVG sources of its icons. |
| `assets/Logo` | The logo (`logo.svg`) and its PNG and ICO versions. |
| `docs` | This documentation, published with GitHub Pages. |
| `Directory.Build.props` | Build settings shared by all projects, including the app version. |
| `Directory.Packages.props` | NuGet package versions for all projects (central package management). |
| `global.json` | The pinned .NET SDK version. |

## Dependencies

Which MDSHO projects each project references:

- MDSHO.Package: MDSHO.App
- MDSHO.App: MDSHO.ViewModels, MDSHO.Data, MDSHO.Core, MDSHO.Common, MDSHO.Infrastructure
- MDSHO.ViewModels: MDSHO.Data, MDSHO.Core, MDSHO.Common
- MDSHO.Data: MDSHO.Core, MDSHO.Common
- MDSHO.Infrastructure: MDSHO.Common
- MDSHO.Tests: MDSHO.App, MDSHO.ViewModels, MDSHO.Data, MDSHO.Core, MDSHO.Common, MDSHO.Infrastructure

MDSHO.Core and MDSHO.Common reference no other MDSHO project, and MDSHO.Infrastructure references only MDSHO.Common.
Third-party packages: Dapper and Microsoft.Data.Sqlite (in MDSHO.Data), gong-wpf-dragdrop (MDSHO.App), Serilog and Serilog.Sinks.File (MDSHO.Infrastructure and MDSHO.App), PixiEditor.ColorPicker,
Microsoft.Extensions.Hosting and Serilog.Extensions.Logging (MDSHO.App). They are listed with their licences in
[THIRD-PARTY-NOTICES.md](https://github.com/ervingegprifti/mdsho/blob/main/THIRD-PARTY-NOTICES.md).

## Composition root

`App.OnStartup` (`src/MDSHO.App/App.xaml.cs`) is the one place where MDSHO is put together:

1. The single-instance check runs first (`SingleInstance` in MDSHO.Common); a second copy shows "MDSHO seems to be
   running already" and exits. When the running copy has said that it is closing, the second one waits for it (up to
   65 s) and then starts.
2. The log file's Serilog logger is created (see [Logging](#logging)).
3. `AppHost.Build` (`src/MDSHO.App/AppHost.cs`) builds a .NET Generic Host with an empty builder (no configuration
   files, no console or event log output). It registers, as single instances: the SQLite data store and its three
   repositories, every MDSHO.Infrastructure service under its MDSHO.Common interface, the Rate / Share actions,
   `AppServices`, the app view model (loaded by `ViewModelFactory` on first use, after the database upgrade), the main
   window and the `WindowFactory`; the About window is created new each time. The container checks every registration
   when it is built. Microsoft.Extensions.Logging goes to the same Serilog logger. The host has no background services,
   so it is built but not started.
4. `AppHost.UseServices` points the static seams of the code that the container does not create at the container's
   instances: `DataStore.Current` (used by the view models), `AppServices.Current` (used by windows created in XAML
   or by other windows, and by the static error dialog), and the view models' process starter, clipboard and
   shortcut file writer.
5. The database is upgraded (a database from a newer MDSHO stops startup with "Please update MDSHO"), the app view
   model is resolved and the saved windows open through the `WindowFactory`.

**Exit** (`App.ExitMdshoCore`) saves the open notes and asks about any that can't be saved; staying is still possible
there. Then MDSHO tells a second copy that it is closing, hides every window, removes the tray icon and runs the rest as
`ExitSteps` (MDSHO.ViewModels) off the UI thread: the backup first, then the last sync. `ExitFlow` shows `ClosingWindow`
("Closing MDSHO..." and the step) only when that takes more than 1 s, without taking the focus, and ends MDSHO after
60 s whatever a step does. At Windows sign-out or shutdown (`SessionEnding`) the same steps run before MDSHO answers
Windows, without that window. The log has the time of each step and of the whole exit.

`App.OnExit` logs the exit, closes the log file and disposes the host, releases the single-instance lock and, after an
import, starts MDSHO again.

The view models are still created by the static `ViewModelFactory` and reach the data through `DataStore`; they are not
constructor-injected yet. Tests replace single services with fakes (`AppServices.Current`, `ShortcutViewModel.ProcessStarter`,
`ShortcutFileService.LinkWriter`), so no test starts a process, opens Explorer or touches the clipboard.

## View models without WPF

MDSHO.ViewModels, MDSHO.Common, MDSHO.Data and MDSHO.Core target plain `net10.0` and reference no WPF assembly
(`ArchitectureTests` fails otherwise), so they can be reused outside the WPF app. The view models expose plain values
and MDSHO.App turns them into WPF ones:

| View model value | In the view |
|---|---|
| `Show...` flags (bool) | `Visibility` through WPF's `BooleanToVisibilityConverter` (`BoolToVisibility`) |
| `IsDocked` (bool) | corner radii through `DockedCornerRadiusConverter`, with the floating radius as the parameter |
| colours as `"#AARRGGBB"` text | brushes through `HexToBrushConverter`; the Settings colour pickers use `HexToColorConverter` (two way) |
| `ShortcutKey` / `ShortcutModifiers` | mapped from WPF keys by `Helpers/KeyInput` |
| screen geometry (`ScreenRect`, `ScreenPoint`) | converted to WPF `Rect`/`Point` by `Helpers/GeometryConversions` |

Drag and drop on a panel's shortcut tree goes through `Helpers/ShortcutDropHandler` (gong-wpf-dragdrop); it calls the
view model's plain methods to move items and to make shortcuts from dropped files and links. `Helpers/WpfBridge`,
connected when the `App` type is first used, makes the view models' prompts (`Dialogs`) MDSHO dialogs.

Every message is the one MDSHO dialog, `MessageWindow`, shown with `MdshoMessage.Show` (the app's own messages are in
`AppMessages`). It has MDSHO's title bar with the logo, an Info or Warning icon, the text in one size and colour (the first
line bold) and OK, OK/Cancel, Yes/No or Yes/No/Cancel. `MessageRules` in Common decides the buttons, the default and the
answer of Esc and the close button. The default button is the strong one and has the focus. Every Yes/No question has No
as its default, so Enter and Esc both mean No, and a question shows its focus ring at once (`FocusRing`). The title bar has
the bar colour (`Theme.BarBackground`); the button bar has the window's own colour (`Theme.WindowBackground`). `ErrorWindow`, `CommandErrorWindow` and `PasteMessageWindow` are
built on it.

Windows destroys a window's owned windows before the window itself, and a modal dialog destroyed that way never returns
from `ShowDialog`. So a panel that closes (a sync can remove it at any time), or a note that does, first closes the dialogs
it owns, directly or through another dialog, the innermost first (`Helpers/OwnedDialogs`). Prompts then mean No. A comment
or snippet is saved without asking; when that fails or its button was deleted, and for changes in Run command, a message
with **Copy text** shows afterwards (`UnsavedText`). A note the panel owns stays open without an owner.

The view models use [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (plain .NET, MIT):

- They derive from `ObservableObject`. Simple properties are generated from fields marked `[ObservableProperty]`,
  with `[NotifyPropertyChangedFor]` for values worked out from them (for example `Preview`, `ToolTipText`, the icon
  glyphs). Extra work after a change goes in the generated `OnXxxChanged` hook (`IsGroupExpanded` saves itself,
  `Name` refreshes the commands in its group). `ShortcutViewModel` still saves its
  other fields from its own `PropertyChanged` handler, so a move can update the parent in memory without saving it again.
- Properties stay hand-written with `SetProperty` when a generated one cannot do the job: a private setter
  (`IsDocked`, `IsEditingTitle`, `EditField`), turning `null` into `""` (`ProcessWorkingFolder` and the Run Command
  window's fields) or a getter that is worked out (`Target`).
- Commands are generated from methods marked `[RelayCommand]` (with `CanExecute =` where there is a check); the names
  the XAML binds to (`PasteShortcutCommand`, `EditRunCommandCommand`, ...) are pinned by a test. Toolkit commands do not
  listen to WPF's `CommandManager`, so `AppViewModel.NotifyPasteTargetsChanged` tells every Paste command to ask again
  after a cut, copy, paste or move.

## Where the data lives

MDSHO stores everything for the current Windows user in one folder, `%LOCALAPPDATA%\MDSHO`:

| Item | Release build | Debug build |
|---|---|---|
| Database (see [Database](database.md)) | `mdsho.sqlite3` | `mdsho-debug.sqlite3` |
| Shortcut files of the buttons (`.lnk`, `.url`) | `shortcuts\` | `shortcuts-debug\` |
| Backups made before an import that replaces the data (the newest 5 are kept) | `ImportBackups\` | `ImportBackupsDebug\` |
| Backups made before a database upgrade | `mdsho.sqlite3.bak-v<N>-<timestamp>` | `mdsho-debug.sqlite3.bak-v<N>-<timestamp>` |
| Automatic backups (see [Automatic backups](#automatic-backups)) | `%USERPROFILE%\mdsho-backups\` | `%USERPROFILE%\mdsho-backups-debug\` |
| Log files (see [Logging](#logging)) | `logs\mdsho-<yyyyMMdd>.log` | the same folder |

Debug builds use their own names so that running the code from Visual Studio never changes the data of the installed
app.

**Names.** The code uses the words of the UI: a panel is `Panel`, `PanelViewModel` and `PanelView`, and its clone is
`PanelClone`. Names that are stored or exchanged keep the old word "window", so older MDSHO versions can still read
them: the tables `MDSHOWindows` and `MDSHOWindowClones`, columns such as `ParentMDSHOWindowID`, the export fields
`windows` and `parentMDSHOWindowID`, and the `Window` default colours kind.

**Names before 1.1.2.** Older versions used `MDSHO.sqlite3` and `MDSHOShortcuts\` (Debug: `MDSHODebug.sqlite3` and
`MDSHOShortcutsDebug\`). At start-up, right after the single-instance check and before anything opens the folder,
`src/MDSHO.Data/DataNamesUpgrade.cs` renames them to the new names: the database together with its `-wal`, `-shm` and
`-journal` files (the case-only rename goes through a temporary name, so the new case is really written on disk), and
the shortcuts folder. It never overwrites or deletes anything: if the old and the new name both exist, MDSHO uses the
new one, leaves the old one as it is and writes a warning to the log. Upgrade backups (`.bak-v*`) keep their old names.
Dropped `.lnk` and `.url` files are stored with their full path in the shortcuts folder (`Shortcuts.Target`), so after
the database upgrade every stored path inside the old folder is moved to the new folder. This runs on every start and
changes nothing the second time, so data imported from an older export file is fixed after the restart too. Every
rename is written to the log.

**The MSIX package folder.** When MDSHO runs as an installed package, Windows may redirect its writes to
`%LOCALAPPDATA%\MDSHO` into the package's private folder,
`%LOCALAPPDATA%\Packages\<package folder>\LocalCache\Local\MDSHO`. This happens unless `%LOCALAPPDATA%\MDSHO` already
existed before MDSHO was installed. The app itself sees the normal path either way, but File Explorer shows the real
location, and uninstalling the package deletes the private folder.

**Browse app data.** The tray menu and each panel's title menu (under **MDSHO**) have **Browse app data**, which opens the folder that
really holds the database and shortcuts: the package's private folder when MDSHO runs as a package and that folder
exists, otherwise `%LOCALAPPDATA%\MDSHO`. The decision is made in `src/MDSHO.Common/AppDataFolder.cs`.

## Logging

MDSHO logs with [Serilog](https://serilog.net/) and its file sink. Only MDSHO.Infrastructure and MDSHO.App reference
Serilog. The other projects log through a small static seam, `AppLog` in `src/MDSHO.Common/AppLog.cs`, which does
nothing until the app plugs in a writer. The host's `ILogger<T>` goes to the same logger, with events of the
`Microsoft.*` loggers below Warning dropped. Tests plug in an in-memory Serilog sink, so they never write log files.

- **Where:** the `logs` folder inside the app data folder, the same folder **Browse app data** opens, so the packaged
  (redirected) case works too. One file per day, `mdsho-yyyyMMdd.log`. A file that reaches 1 MB rolls over to a new
  one, and at most 14 files, none older than 14 days, are kept. Minimum level: Information.
- **Set-up:** `src/MDSHO.Infrastructure/Logging/AppLogging.cs` creates the logger right after the single-instance
  check; the host owns it. The log is flushed and closed in `App.OnExit`, before the restart after an import. If the folder can't be created, MDSHO
  runs without file logging. Logging never throws.
- **What is logged:** startup (version, Windows version, 64-bit, packaged, app data folder, database version) and exit,
  each database upgrade step and the `.bak` backup, a database from a newer MDSHO, export and import (start, counts,
  failure), and every error the error window shows, including the global unhandled-exception handlers (the window
  logs inside `ErrorDialog`).
- **Run commands:** a run command that can't be started is logged with the program name and the Windows error code
  only. The arguments and the working folder are never logged, because they can contain passwords or server names, and
  .NET copies the working folder into its exception message. A declined administrator prompt is logged at Information.

The error window shows a short message and the exception's message, never the stack trace. **Copy details** puts the
full exception text on the clipboard, and **Open logs folder** opens the logs folder.

## Export and restore

**Export...** (Settings > Backups) saves everything to one `.zip` file, named
`MDSHO-export-<PC>-<yyyy-MM-dd-HHmm>.zip` by default, where you choose. The file contains:

- `manifest.json`: the format name (`MDSHO-export`) and version, the MDSHO version and database version that wrote it,
  the date, and the counts of panels (`windows`), clones, shortcuts, note windows and files;
- `data.json`: all panels (`windows`), clones and shortcuts (panels and clones with their pin); the note window places (where each note window was, its size,
  state, whether it was open, pinned or wrapped, and its text size), each linked to its note by the note's ID; the
  default colours (`defaultColors`: `Window` for panels and `Note`, `null` when never set); and three settings (`settings`:
  `WindowTheme`, `BringToFrontShortcut` and `RememberScreenSetupPlaces`, `null` when never set). Settings tied to the PC
  (backups, the review prompt, the last Settings page) are never in the file. From 1.30.0 each panel and shortcut also
  has its `syncId`, `sortKey`, `changedAt` and `changedBy`, and `deletedItems` lists the deleted panels and buttons
  (see [Database](database.md#synced-and-local)). A replace keeps the IDs in the file; Add as new, and files from before
  1.30.0, get new IDs, and older files' `position` numbers become sort keys in the same order;
- `shortcuts/`: the shortcut files of the buttons.

**Restore...** (Settings > Backups) opens `RestoreWindow`: a table (When, Who, Where, Reason, Size) of `BackupService.RestorePoints()`,
the backups in this PC's backup folder and, when sync is on, every PC's backups in the sync place, newest first.
**Browse...** picks any `.zip`. `App.RestoreFrom` first checks the whole file (format, versions, counts, size limits),
asks once, and then **replaces** all current data (`ImportMode.Replace`), after saving an automatic export of the current
data in the import backups folder. A backup in the sync place is copied to a temp file first. The data layer still has
`ImportMode.AddAsNew` (the panels added next to the existing ones, with new IDs and new shortcut file names), but no
menu or window offers it any more.

The database part of an import runs in one transaction. The shortcut files are put in place just before it commits, in
a way that can be undone: Replace renames the shortcuts folder aside and the new files' folder in its place, and deletes
the old folder only after the commit. A failed import rolls back the database and puts the files back, so it leaves the
existing data as it was. MDSHO restarts after a successful import.

If the database can't be opened at start (a corrupt file, or an upgrade that failed), MDSHO offers to restore the latest
automatic backup (the default), start with empty data, or exit. Without a backup, exit is the default. The first two
rename the old file to `MDSHO.sqlite3.unreadable-<time>` and make a new database. Export files from older MDSHO versions still import; missing newer fields get their defaults.

The format version is 4 since 2.2.23: 2 added the note window places, 3 the default colours and settings, 4 the images
pasted in notes. MDSHO reads formats 1 to 4. A format 1 file has no note window places, so its notes open in default
windows; format 1 and 2 files have no colours or settings, so the ones on this PC stay as they are.

Format 4 lists each image in `data.json` (`images`: hash, width, height and time added) and stores its PNG as
`images/<hash>.png`, uncompressed. Replace puts back exactly the file's images; Add as new adds the ones this PC lacks.
An image whose bytes don't match its hash stops the import. An import may be up to 1 GB unpacked.

Only **replace** applies the default colours and settings: a value in the file is saved, a `null` removes this PC's
value (its default applies), and a missing one is kept. Replace also deletes the places remembered for each screen
setup, so the imported places are what shows after the restart. If another app holds the imported Bring panels to front
shortcut on this PC, MDSHO turns it off and says so after the import. **Add as new** leaves colours, settings and
screen setup places alone. An import links each place to its note's new
ID (Add as new gives new IDs) and skips a place whose note is not in the file. Before the import MDSHO saves the open
notes; after it, it closes them without saving, so the old windows can't write over the imported places. After the
restart the notes the file had open come back where they were.

The code is in `src/MDSHO.Data/DataExporter.cs`, `DataImporter.cs` and `DataPortability.cs`.

## Automatic backups

`src/MDSHO.ViewModels/BackupService.cs` writes the same zip as Export data to a local folder, by default
`%USERPROFILE%\mdsho-backups` (MSIX deletes the app's own data folder on uninstall, and antivirus ransomware
shields and Windows' Controlled folder access block writes to Documents). There is no cloud
API: a OneDrive or Google Drive folder gives a cloud copy. The manifest also holds the PC name (`pcName`, optional).

- It checks at start and every hour. A backup is due when backups are on, the last one is 24 hours old or more, and
  `DataExporter.DataHash()` (a SHA-256 of data.json and the shortcut files, without the export time) changed.
- On exit (Exit, and Windows sign-out or shutdown through `SessionEnding`), after open notes are saved, `App` calls
  `RunOnExit()`: a backup when backups are on and the hash changed, whatever the last one's age. It runs on the way out,
  only on this PC (the sync place gets it at the next start), shares the lock, and a failure is only logged and saved for
  Settings.
- Files are `MDSHO-backup-<PC>-<tag>-yyyy-MM-dd-HHmmss.zip`. The tag says why, so a cloud copy shows it without a
  download; `BackupFiles` makes and reads the names, and the Restore window's Reason column shows the text:

  | Tag | Reason | Made by |
  | --- | --- | --- |
  | `daily` | Daily | `RunIfDue()` |
  | `exit` | On exit | `RunOnExit()` |
  | `manual` | Manual | `BackUpNow()` (Settings > Back up now) |
  | `update-2.2.16-2.2.17`, `update-to-2.2.17` | App update 2.2.16 → 2.2.17, App update to 2.2.17 | `BackUpOnVersionChange()` |
  | `dbupdate-2.2.16-2.2.17`, `dbupdate-to-2.2.17` | App and DB update 2.2.16 → 2.2.17, App and DB update to 2.2.17 | `BackUpOnVersionChange()` |
  | `before-sync` | Before sync | `BackUpForSync()` |
  | `before-2.2.15` (names from before 2.2.16) | App and DB update to 2.2.15 | the old upgrade backup |
  | none (names from before 2.2.16) | — | |

  The PC is the shortest part before a known tag, so PC names with dashes still read right. MDSHO 2.2.15 and older
  read the new names too: they list them with the tag as part of the PC (`HOMEPC-daily`; `before-sync` reads as
  before) and never delete them, as they only delete names without a tag.
- After each backup, the oldest of this PC's backups past the keep count are deleted, of every reason and old names
  alike, oldest first by the time in the name. Other PCs' files and other files (before-import backups, exports) are
  never touched, so several PCs can share a folder.
- At start, before the database upgrade, `App` calls `BackUpOnVersionChange()`, whatever the on/off setting. It makes a
  backup at the first start of a new app version: `dbupdate` when the database will be upgraded (read from the old
  tables as they are, with the old database version in the manifest), else `update`. After a start that worked, `App`
  calls `RememberAppVersion()`, which saves the version in `LastAppVersion` (Local); the next version change reads the
  old version from it, and the name says `to` when it isn't known (the first start of 2.2.16, say). A new install
  without data makes none, nor a database from a newer MDSHO (startup stops there). A failure is logged and MDSHO
  starts anyway.
- A failure shows no popup: it is logged and saved (`BackupLastError`) for the red line in Settings > Backups. A denied
  write says the antivirus or Windows blocked MDSHO. A denied delete of an old backup is only logged.
- A saved folder that is an old default (`MDSHO backups` in the profile or Documents folder, from 1.12.0 and 1.12.1)
  counts as no folder chosen, so the current default applies; files there are left alone.
- The settings are in `AppSettings` (see [Database](database.md)). Restore's Browse... dialog opens in the backup folder.
- **Keep my backups in the sync place** (`BackupKeepInSyncPlace`, Local, off by default): while sync is on, every backup
  (daily, on exit, Back up now, before sync) is also written through the sync store (`SyncService.CurrentStore()`) to
  `<device id>/backups/<name>` in the sync place, and this PC's backups there, of every reason, are kept to the same
  count. The copy runs in the background, never at exit: the place must answer within 5 seconds and the copy finish
  within 2 minutes, or it is given up. `CopyMissing` compares this PC's backup folder with the place and copies what is
  missing or has another size, within the newest that are kept, so nothing has to remember what waits. It runs after
  each backup and at start, which is when the exit backup goes, and every hour after a copy that failed. A failure keeps the local backup and is saved as `BackupLastSyncError`
  ("saved on this PC, but not in OneDrive: ..."). Sync ignores the `backups` folder (it reads only `index.json`,
  `packs`, `items` and `blobs`), so backups don't change `SyncIndex.CurrentFormat`.

## Sync

Sync (2.0.0) keeps the panels and buttons of several PCs the same through a folder they all reach; there is no server.
App settings and default colours are not synced: every one is Local in `SyncFields.cs`, so each PC keeps its own.
From 2.1.0 the place can also be Google Drive or OneDrive, reached over their APIs.

- **Store** (`src/MDSHO.Data/Sync/SyncStore.cs`, 2.1.0): the engine does all its file work through `ISyncStore` (the
  PCs there, read, write a new file, replace the index, list and delete old files). `FolderSyncStore` is the folder as in
  2.0; `GoogleDriveStore` and `OneDriveStore` (`Sync/Cloud/CloudStores.cs`) replace the index in one content update, so
  there is no rename step, and keep the pack-files-first order. `sync.json` at the root names the kind (`Folder`,
  `GoogleDrive`, `OneDrive`) and format; the first PC writes it, and a PC of another kind reads and writes nothing
  (`SyncResult.OtherKind`, the OtherKind state).
- **Google Drive**: Drive API v3 over `HttpClient`, scope `drive.file`. A folder **MDSHO Sync** in My Drive (the oldest
  one when two PCs made one at once), one subfolder per PC; files are found by name in their parent, made with a metadata
  call and filled with one media upload.
- **OneDrive**: Microsoft Graph in the app folder (`/me/drive/special/approot`), by path; a PUT replaces content,
  `sync.json` is made with `conflictBehavior=fail`. The account shown is the app folder's `createdBy.user` (email, else
  name): the scope is only `Files.ReadWrite.AppFolder`, and `/me` would need `User.Read`.
- **Log**: one line per round (why it ran, how long, how it ended, changes applied and files written), one per status
  change and next retry, the folder watcher starting and stopping, each cloud check ("nothing new" or "changes found")
  and each failed cloud call (method, API and status; never addresses, IDs, tokens, accounts or data).
- **HTTP** (`CloudHttp`): the bearer token, one refresh after a 401 (then signed out), and tries again after network
  errors, 429 and 5xx, as long as Retry-After says or 1, 2, 4... s (at most 30 s, 5 tries); then the place counts as
  unreachable, like a missing folder.
- **Sign-in** (`Sync/Cloud/CloudAuth.cs`): OAuth 2.0 for desktop apps with PKCE (S256) in the default browser and a
  loopback redirect (`LoopbackListener`: Google `http://127.0.0.1:<port>/`, Microsoft `http://localhost:<port>/`, any
  free port; it also listens on `::1` for localhost). Google asks for `drive.file`, Microsoft for
  `Files.ReadWrite.AppFolder offline_access` with personal accounts (`consumers`). The refresh token is kept with DPAPI
  (CurrentUser) in a local setting; `CloudTokenSource` refreshes access tokens and saves a rotated refresh token.
  Disconnect revokes at Google (Microsoft has no revoke call for it) and forgets it. The client IDs are in
  `SyncClients`; while they are empty, Connect says the choice is not set up yet.

- **Folder files** (`src/MDSHO.Data/Sync/SyncFolder.cs`): one subfolder per PC, named by its `DeviceId`; only that PC writes
  in it. `index.json` lists the PC's items (`syncId` → hash of the item, its `pack`, change record, `seq`), its
  shortcut files (`blobs`, and `blobPacks`: hash → pack), its deletes and how far it merged each other PC (`seen`), with
  a `check` (SHA-256 of the rest). Format 2 (2.2.4) puts the items in item packs and the shortcut files in blob packs,
  `packs/<sha256>.json`, so a first sync makes a handful of requests, not one per item: an item pack is a JSON array
  of the item files, a blob pack maps each file's hash to its base64 bytes. An item goes to a pack by a hash of its
  `syncId`, a blob by its hash, over `itemBuckets` / `blobBuckets` packs: a power of two so each holds about 200
  items or 1 MB, kept while it needs between a quarter and twice as many (`SyncFolder.Buckets`), so a change rewrites
  only the pack that holds it. Packs are named by the hash of their content and never change; a pack whose hash
  doesn't match is still being copied (or broken): its items wait for the next round (`SyncResult.Waiting`). A write
  puts the packs the last index didn't list first, then `index.tmp`, then renames `index.json` to `index.prev.json` and
  `index.tmp` to `index.json`; a bad `index.json` means `index.prev.json` is read. Packs no index uses are deleted
  after 7 days. A PC with a newer `format` is not read (MDSHO 2.2.3 and older show a format 2 PC as having a newer
  MDSHO). Format 1 folders (one file per item, `items/<sha256>.json`, and per shortcut file, `blobs/<sha256>.bin`) are
  still read; a PC's first format 2 round writes its index twice (so `index.prev.json` is in packs too) and then
  deletes its own format 1 files at once. Format 3 (2.2.23) adds note images: a note's item lists the hashes of its
  images (`images`, only when it has some), and each PNG is a blob under that hash. A PC writes format 3 only once a
  note it syncs holds an image (so older MDSHO keeps reading it until then) and never goes back to 2. A reader
  downloads only the images it lacks and keeps them in the merge's transaction; an image the writing PC no longer has
  is left out of the list.
- **Engine** (`SyncEngine.Run`): reads the entries of each other PC with a `seq` above the last one merged (downloading
  only the packs that hold them, each once a round, and no shortcut file this PC already has for that button), merges
  them into this PC's data in one transaction, then writes this PC's index when an item or delete changed (a round
  that only read writes nothing; `seen` is also kept in the `SyncSeen` setting). Items are matched only by `SyncId`.
  Per item the newer `ChangedAt` wins, a tie goes to the higher device id. Each item file carries the version it was
  changed from (`baseAt`, `baseBy`): a losing version the winner was not made from is a clash, and its texts (note,
  snippet, comment) go into `History` with `FromPc`. A change to a button whose open window has unsaved typing waits
  for a later round (nothing is forced); after the round the app shows the saved texts in the other open windows
  (`TextEditWindow.ShowSyncedTexts`, the old text into `History`). An item whose group is gone goes
  to the top of its panel, a deleted panel with a living item comes back, and of two moves that make a loop the older
  one is undone; these fixes are new changes by this PC, so they reach the others. Writes set `ChangedAt` themselves,
  so the triggers keep the other PC's change record.
- **Service** (`src/MDSHO.ViewModels/SyncService.cs`): no timed loops; a round runs when something changed, each in
  the background. Rounds run at start, at exit, on Sync now, and `ChangeWait` (2 s) after a save here: the data layer
  raises `DataChanges.Saved` after each write or commit, and the round runs only when `SyncEngine.ChangeStamp` (panels,
  buttons, deletes and this PC's name) moved since the last round that reached the sync place (more saves in the wait
  push it back; a save during a round means one more after it; a round's own saves start nothing). With Folder,
  `ISyncFolderWatcher` (a FileSystemWatcher in the app) starts a round after the same wait when a file in another PC's
  folder changes; this PC's own files, backups, `.tmp` files and `index.prev.json` are ignored. When the folder goes
  away the watcher stops and tells the folder itself; a round then finds out, and the watcher starts again after a
  round that reached the folder (also when it was missing at start). Google Drive and OneDrive can't notify, so
  `CheckForChanges` runs at wake (PowerModeChanged Resume), unlock (SessionSwitch SessionUnlock) and Bring panels to
  front: `SyncEngine.OthersStamp` lists the PCs and reads each index's version from its metadata (`ISyncFileVersions`,
  nothing downloaded) and a round runs only when it differs from the last round's (during a round: one more after it).
  A round that can't reach the sync place tries again after `FirstRetry` (30 s), doubling up to `LongestRetry` (15 min),
  on `RetryTimer`, apart from the change wait; a save meanwhile waits for that retry. The exit round
  (`RunOnExit`) is skipped when `ChangeStamp` says that everything was sent; a round that is only reading is stopped
  (`SyncStop`, checked before each pack and before the index), so the sync place always stays whole. The exit round and
  the folder check when turning on give up after `WaitLimit` (5 s), so a hanging folder never blocks closing. Turning on makes a
  backup first (`BackupService.BackUpForSync`, kept like the other backups). The app hands a round's result to
  `AppViewModel.ApplySync`, which opens, closes and rebuilds the panels it changed. A panel new to this PC is inserted
  at `SyncOptions.NewPanelPlace` (the app passes `SyncService.CentreOf` the primary screen, like New panel), each next
  one in the round 30 px right and down; without it, at 100, 100.
- **Progress and the sync dot**: a round calls `SyncOptions.Progress` (items done, items in all) after each item it
  reads and each pack it writes; `SyncService` turns that into the percent,
  "84 of 200 items" and the time left for rounds of more than `BigRound` (20) items. `SyncIndicator` (`src/MDSHO.ViewModels/SyncIndicator.cs`) gives every panel's title bar its dot:
  hollow while sync is off, filled while connected, fading after a round has run a second, orange on a problem.
  Its tooltip is built when it opens, so "5 minutes ago" is never old. Nothing here may hold up the window's thread, or
  typing in a note stalls: the status comes from memory (`SyncService.ReadStatus` reads it when it changes), the check
  after a save runs in the background, only one dot update waits at a time, and the fade takes 5 steps a second.
  `AppServices.Sync`'s setter moves it to the service the app
  starts after the panels opened.

## What's new

`CHANGELOG.md` is embedded in the app and read by `Changelog` (`src/MDSHO.Common/Changelog.cs`): Added shows as New, the
others under their own name. Two windows show it, from 2.0.0 on:

- **After an update** (`WhatsNewWindow`): every change since the old version. `App.RememberVersion` gives
  `WhatsNewPrompt.RecordUpdate` the version that ran last, before `RememberAppVersion()` overwrites it, and it is kept in
  `WhatsNewFrom` (Local) until the popup shows. `WhatsNewPrompt.Start` shows it 5 seconds after the panels open, without
  taking the focus, or 5 seconds after that again while another MDSHO dialog is open. It doesn't show on a new install,
  after a downgrade or when the old version isn't known. A failure is logged and tried again at the next start.
- **What's new** in the panel title menu (under **MDSHO**) and the tray menu (`AllUpdatesWindow`): one section per
  Major.Minor (`Changelog.Sections`), with the exact version beside each change. Modal like About, and topmost like it,
  so a pinned panel can't hide it. Choosing it in the tray again brings the open one to the front; under another dialog,
  that dialog stays on top.

The icon in the menus and in both title bars is an asterisk of a text font (`IconGlyphs.WhatsNew`, `WhatsNewFont`), centred by
`GlyphIcon.CentredShape`.

## Review prompt

`src/MDSHO.ViewModels/ReviewPrompt.cs` decides when the one-time "Enjoying MDSHO?" window (`ReviewWindow`) shows:
only for Microsoft Store installs (`Package.Current.SignatureKind == Store`; otherwise it logs why once and stays off),
installed 14 days (from `ReviewFirstStart`), used on 7 different local days, a minute after start, and not while another
MDSHO dialog is open (it tries again a minute later) or the What's new popup of an update still has to show. A long run
checks every hour, so new days count. Later or X on the
first showing asks again after 30 days; there are at most two showings. **I already rated** (`ReviewPrompt.AlreadyRated`)
records `ReviewRated` without calling the Store, because MDSHO can't see a rating made in the Store itself; the prompt
then never shows again. Off in the Debug build. It opens with
`ShowActivated=false` beside the panel used last (`PanelView.LastUsed`), else bottom-right of the primary screen.

Rate (the prompt, the panel menu and About) goes through `StoreActions.RateAsync`. On a Store install it shows the Store's
in-app rating dialog (`Infrastructure.StoreRating`: `StoreContext.RequestRateAndReviewAppAsync`, initialised with an MDSHO
window handle). A rating raises `StoreActions.Rated`, which stops the prompt for good; a cancel counts as Later; a
failure opens the Store review page and also counts as rated. Other installs open the Store review page as before.
The clock, timer, dialog check and the rating dialog (`IStoreRating`) are injected, so the rules are tested without
waiting or calling the Store. The settings are in `AppSettings`.

## Bring panels to front

A global keyboard shortcut (default **Ctrl+Shift+Alt+M**) and the first tray menu item bring every visible panel above
the other windows; pressing it again, Esc in a panel or opening a button sends them back. The parts:

- `src/MDSHO.Common/Hotkey.cs`: the shortcut as plain values (modifiers and a Win32 virtual key), which combinations are
  allowed (Ctrl, Alt or Win with a key whose name doesn't depend on the keyboard layout), and its text in the Settings
  box (`Ctrl + Shift + Alt + M`), the tray menu and the database (`Ctrl+Shift+Alt+M`, or `Off`).
- `src/MDSHO.Common/PanelsToFront.cs`: bring to front and send back, deciding from what is on screen. When another app's
  normal window covers a panel, it brings the panels up and remembers the window in front and, for each panel, the
  window right above it, so sending back puts each panel where it was in the z-order and gives the focus back. When the
  panels are already in front without it (a panel has the focus, or no other app's window is above any panel; MDSHO and
  always-on-top windows don't count), the press sends each panel behind the nearest other app's window below it and
  focuses the one under the top panel. Switching to another app ends it without moving anything. Pinned panels (Keep
  on top) stay on top: they don't count as covered or in front and are never sent back. With only pinned panels, the
  press just focuses them and the next one gives the focus back.
- `src/MDSHO.ViewModels/BringToFrontShortcut.cs`: the saved shortcut (the `AppSettings` table, see
  [Database](database.md#appsettings); exported, and set by an import that replaces the data). It registers the shortcut
  at startup; when another app holds the keys it stays unregistered without a message, and the Settings window shows it
  in red. After a Replace import, `ApplyImported()` registers the imported keys; if another app holds them it turns the
  shortcut off and the import's message says so.
  `ShortcutRecorder.cs` is the Settings box (record, Default, Off); each takes effect at once.
- `src/MDSHO.Infrastructure/GlobalHotkeyService.cs` (`RegisterHotKey` with `MOD_NOREPEAT` on a message-only window,
  released at exit) and `WindowZOrder.cs` (z-order and foreground window calls) are the thin Win32 part;
  `src/MDSHO.App/Helpers/WpfPanelWindows.cs` raises the panels (Topmost on and off; a
  pinned one only to the top of the windows on top) and focuses the first one's buttons.

## Keep on top

Each panel and clone has its own pin (`IsTopmost` of its row, see [Database](database.md#mdshowindows)), set as the
window's Topmost by `PanelView`. The pin button, shaded with a tint of the title text colour while on, and **Keep on top**
in the title menu set it. MDSHO's dialogs are Topmost or owned by a Topmost window, so they show above a pinned
panel. A note is a normal window: `src/MDSHO.App/Helpers/PinnedPanels.cs` shows a note the user opens above the pinned
panels until the user leaves it, without changing the note's own pin. Windows moves owned windows on and off the top
with their owner, so a pinned panel owns no notes; a note released this way stays without an owner, like every note opened
at its saved place.

## Places per screen setup

MDSHO remembers, for each screen setup (each set of connected screens), where every panel, clone and open note window
was, and moves them there when the screens change (on by default; **Remember panel places for each screen setup** in
Settings). The parts:

- `src/MDSHO.Common/ScreenSetups.cs`: plain logic. `ScreenSetup` identifies a setup from the screens' resolutions,
  which one is primary, and each screen's column and row (how many screens are entirely left of it and above it), for
  example `1920x1080*@c0r0|2560x1440@c1r0`. Device names, which Windows renumbers, and exact offsets don't count. It
  names the setup ("2 screens: 1920×1080, 2560×1440", primary screen first, then left to right) and turns a 1.7.0 key
  (device names and bounds) into the new one (`FromLegacyKey`). `ScreenSetupPlacement` says which screen a window is mostly on
  and whether it is docked left or right, and chooses where it goes: its saved place (a docked one docked again to that
  screen's working area), otherwise where it is, and pulled onto a screen when its title bar can't be reached
  (`ScreenGeometry.EnsureOnScreen`, the startup rule). A docked panel goes to the screen under its saved place, since a
  saved device name may be out of date. `Debouncer` counts several display changes within 1.5 seconds
  as one.
- `src/MDSHO.ViewModels/ScreenSetupTracker.cs`: the tracker, created by `AppServices` and started after the windows and
  notes open. It saves places (`Remember`) for the current setup; panels and clones call it where their own place is
  saved (end of a move or resize, dock, centre, Bring panels to this screen, a new panel or clone), note windows when their
  place is saved (also after Bring panels to this screen, `TextEditWindow.BringAllTo`). On a display change it waits,
  then identifies the setup: a known one moves every item to its saved place, a new one only pulls items that are off
  screen back; then it saves every item's place for that setup. With the setting off it still tracks
  the setup and saves places, but moves nothing. It never saves while a change is
  waiting or while it moves the windows, and drops a save when the screens no longer match the current setup (Windows
  can move windows before the event comes), so one setup's moves never land in another setup's places. Each time a
  setup becomes the current one it records the time (`LastUsed`) and forgets the least recently used setups beyond
  `MaxSetups` (10), never the current one. At startup it first merges setups whose keys now mean the same screens (1.7.0
  keys), keeping the most recently used one's places. The tray menu's **Screen setups** submenu uses `KnownSetups` (most
  recently used first), `PutBack` and `ForgetOthers`.
- `PanelPlacedItem` (same file) moves a panel or clone through its view model and saves its own row too;
  `src/MDSHO.App/Helpers/NoteWindowPlacedItem.cs` moves a note window's normal bounds (a maximized note is maximized
  again on its new screen).
- `src/MDSHO.Infrastructure/DisplayChangeWatcher.cs` listens to `SystemEvents.DisplaySettingsChanged` (Windows'
  `WM_DISPLAYCHANGE`); the app passes each event to the tracker on the UI thread, and
  `src/MDSHO.App/Helpers/DispatcherOneShotTimer.cs` is the wait.
- The places are in the `ScreenSetups` and `ScreenSetupPlaces` tables and the setting in `AppSettings` (see
  [Database](database.md#screensetups)): on this PC only and not exported. An import that replaces the data keeps the
  setups but deletes their places; the setting is exported and set by such an import.

## Block selection in a note

`AvalonNoteEditor.Blocks.cs` (in `src/MDSHO.App/Editors/`) adds the block (vertical) selection of the Note window: the
mouse, the keys, and every change of the text a block makes. AvalonEdit's own rectangular selection stays off: it
counts the room past a line's end in the tab width, which is a text box's here, and in a font of uneven letter widths it
types at another place on each line.

- `BlockSelection` is an AvalonEdit `Selection` that keeps the part of each line by itself, as places in the text (and
  spaces past its end). Selecting works these out from two distances from the left; typing then moves each on its own.
- A picture and a redaction bar are one step of the layout, so a side is never inside one.
- Any change of the text but the block's own ends it. AvalonEdit's undo sets the block of before again.
- `INoteEditor.BlockRows` tells the window and its helpers there is a block. `SelectedText` is then its text only;
  what searches for the selected text uses `SelectedPiece()`, which is "" for a block over several lines.
- The clipboard has the text with one line per row and three marks that it is a block (`NoteClipboard.MarkAsBlock`):
  MDSHO's own, `MSDEVColumnSelect` (Visual Studio and Notepad++; only that it is there counts) and
  `Borland IDE Block Type` (Notepad++; one byte, 2). Any of them makes a paste a block.

## Window theme

**Window theme** in Settings (Same as Windows, Light or Dark) changes MDSHO's own windows and menus: Settings, Colours
(but not its colour swatches and palette), Run command, Examples, About, the error windows, the Comment window, the
right-click menus and the tray menu. Panels, clones and notes keep their own colours. Settings saves and shows a choice
at once. The parts:

- `src/MDSHO.ViewModels/WindowThemeSetting.cs`: the choice, saved in `AppSettings` (`WindowTheme`), and the theme in
  use. Same as Windows asks `IWindowsAppMode`, which `src/MDSHO.Infrastructure/WindowsAppMode.cs` reads from
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` and watches through
  `SystemEvents.UserPreferenceChanged`.
- `src/MDSHO.App/Themes/Light.xaml` and `Dark.xaml`: the same `Theme.*` brushes. Light has the colours the windows
  always had and no styles; Dark also styles the right-click menus. The windows use the brushes through
  `DynamicResource`, so they change at once.
- `src/MDSHO.App/Helpers/WindowThemes.cs`: puts Light or Dark in the app's resources, follows the setting, and adds
  `Themes/DarkControls.xaml` (dark text boxes, combo boxes, check boxes, radio buttons, buttons and lists) only to the
  windows marked `WindowThemes.IsThemed="True"`, and only in Dark. It also gives the WinForms tray menu
  `DarkTrayMenuRenderer` and light icons in Dark, and the Windows look in Light. Tooltips have their own look in both themes (see Buttons).
- `WindowThemeAppTests` fails if a themed window gets a hard-coded colour.

## Text history preview

While a date in the **Text history** menu is highlighted, `TextEditWindow.HistoryPreview.cs` shows that text in a second
editor laid over the window's own (the same kind of editor, with its own highlights and paragraph marks, no mouse and no
keyboard). The window's editor keeps its text, cursor, selection, scroll place and undo steps, only out of sight, so the
save timer, a sync, closing and exit never see the earlier text. The layer is made at the first date, used again for the
next ones and removed when the menu closes. It shows after the waiting mouse moves and keys, so moving fast over
the dates loads only the last text, and it scrolls to `TextHistory.FirstDifference`.

## Settings window

`src/MDSHO.App/SettingsWindow.xaml` has a list of pages on the left (`ListSettingsPages`: Appearance, General,
Keyboard, Screens, Backups, Sync) and shows the chosen page on the right. All pages share one cell of `PanelBody`; hidden pages keep
their space, so the window fits the tallest page and its height never changes. There is no Apply: every change is saved
as it is made, and closing just closes. Long messages (a taken shortcut, a backup or sync error, the sync bar) go in the
footer for the page shown (`SetMessage`, `ShowFooter`). The page used last is saved in `AppSettings` (`SettingsPage`).
To add a page, add a `ListBoxItem` to the list and a panel in `PanelBody` with `Style="{StaticResource StyleSettingsPage}"`
and its `Tag` bound to that item.
Every outer margin of the page is 26 px; the list starts at that height too, so its first item lines up with the page
name (`StyleSettingsCategory`, 15 px semibold). The footer (`Footer`, on `Theme.WindowBackground`) is 78 px high on every
page, its message top left. Each control has a label above it (`StyleFieldLabel`: 14 px under the control before, 4 px
above its own) with an (i) (`StyleInfo`) whose tooltip is the description. Buttons on the pages are Quiet.

## Buttons

`App.xaml` has the two looks of every button in MDSHO's windows, 26 px high and at least 80 px wide: `StyleStrongButton`
for the one Enter presses, `StyleQuietButton` for the others. `StyleTitleBarButton` is the title bar button of every
window but the panels, whose own (`PanelView.xaml`) show a tint of the title text colour on hover and press. Don't paint
a button with a local Background: it would lose its hover and press.

The look is like Claude's buttons. In Light the strong button is near-black with white text, a bit lighter on hover and
black when pressed; in Dark it is near-white with dark text, a bit darker on hover and white when pressed. Quiet buttons
are white (Light) or dark grey (Dark) with a thin outline (`Theme.ButtonBorder`, `Theme.QuietButtonBorder`, drawn over
the fill). A disabled button is pale (40%); the focus ring is `StyleFocusRing`. The footers of the dialogs have the
window's own colour, with no line above them; the title bars keep `Theme.BarBackground`.

Every tooltip gets the implicit `ToolTip` style in `App.xaml`: near-black with white text in both themes
(`Theme.ToolTip*`; Dark adds a thin border), 6 px corners, padding 8,5, a soft shadow, and plain text that wraps at
440 px. The box sits 6 px inside its popup for the shadow, and the offsets move the popup back by the same amount. The
tray icon's tooltip is drawn by Windows and keeps its look.

## Database upgrades

The database carries its schema version (`PRAGMA user_version`). At start-up, `src/MDSHO.Data/SchemaManager.cs`:

1. creates the database at the latest version if there is none;
2. refuses a database that is newer than the app, without changing it (the app then asks you to update MDSHO and
   exits);
3. otherwise copies the database next to itself as `mdsho.sqlite3.bak-v<old version>-<yyyyMMddHHmmss>`, if there is
   anything to upgrade, and then
4. applies each missing upgrade step in its own transaction.

The steps are only ever appended, never edited. The full history is on the [Database](database.md#upgrade-history)
page.
