using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MDSHO.Common;
using MDSHO.Data;

namespace MDSHO.ViewModels {

  /// <summary>
  /// Automatic backups: the same zip as Export data, written to a local folder (%USERPROFILE%\mdsho-backups unless the user
  /// picks another, such as a OneDrive or Google Drive folder). Checked at start and every hour: a backup is written when
  /// backups are on, the last one is 24 hours old or more, and the data changed. Keeps the last N regular backups of this
  /// PC. Settings are in AppSettings, on this PC only. A failure is logged and saved for Settings, never shown in a popup.
  /// With "keep my backups in the sync place" on and sync on, each backup is also copied, in the background, to this PC's
  /// area of the sync place (a folder, Google Drive or OneDrive) under backups/, keeping the same number there.
  /// </summary>
  public sealed class BackupService {
    /// <summary>AppSettings key: "On" or "Off". No row means on.</summary>
    public const string OnKey = "BackupOn";
    /// <summary>AppSettings key: the folder. No row or "" means the default folder in the user's profile folder.</summary>
    public const string FolderKey = "BackupFolder";
    /// <summary>AppSettings key: how many regular backups of this PC to keep (one of <see cref="KeepChoices"/>).</summary>
    public const string KeepKey = "BackupKeep";
    /// <summary>AppSettings key: when the last regular backup was written (UTC, round-trip format).</summary>
    public const string LastTimeKey = "BackupLastTime";
    /// <summary>AppSettings key: the data hash of the last regular backup.</summary>
    public const string LastHashKey = "BackupLastHash";
    /// <summary>AppSettings key: the reason the last backup failed; "" after a success.</summary>
    public const string LastErrorKey = "BackupLastError";

    /// <summary>AppSettings key: "On" keeps every backup in the sync place too. No row means off.</summary>
    public const string KeepInSyncPlaceKey = "BackupKeepInSyncPlace";
    /// <summary>AppSettings key: why the last copy to the sync place failed; "" after one that worked.</summary>
    public const string LastSyncErrorKey = "BackupLastSyncError";
    /// <summary>The subfolder of this PC's area in the sync place that holds its backups (older MDSHO ignores it).</summary>
    public const string SyncPlaceFolder = "backups";

    /// <summary>The keep counts Settings offers.</summary>
    public static readonly int[] KeepChoices = { 3, 5, 10, 20, 30 };
    /// <summary>The keep count without a setting.</summary>
    public const int DefaultKeep = 10;
    /// <summary>How often the check runs.</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);
    /// <summary>How old the last backup must be before the next one.</summary>
    public static readonly TimeSpan DueAfter = TimeSpan.FromHours(24);

    private readonly TimeProvider clock;
    private readonly string machineName;
    private readonly string pc;
    private readonly string profileFolder;
    private readonly string documentsFolder;
    private readonly string appVersion;
    private readonly IOneShotTimer timer;
    private readonly Action<Action> runInBackground;
    private readonly object writing = new object();
    private bool running;

    /// <param name="clock">The time.</param>
    /// <param name="machineName">The PC name (Environment.MachineName in the app).</param>
    /// <param name="profileFolder">The user's profile folder (%USERPROFILE%). Not Documents: ransomware shields and
    /// Controlled folder access block writes there.</param>
    /// <param name="appVersion">This MDSHO's version, for the name of the backup before a database upgrade.</param>
    /// <param name="timer">Calls back after the hour.</param>
    /// <param name="runInBackground">Runs the check (Task.Run in the app).</param>
    /// <param name="documentsFolder">The user's Documents folder, only to recognise the old default folder there.</param>
    public BackupService(TimeProvider clock, string machineName, string profileFolder, string appVersion, IOneShotTimer timer, Action<Action> runInBackground, string documentsFolder = null) {
      this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
      this.machineName = machineName;
      this.pc = BackupFiles.SafePcName(machineName);
      this.profileFolder = profileFolder ?? "";
      this.documentsFolder = documentsFolder;
      this.appVersion = appVersion;
      this.timer = timer ?? throw new ArgumentNullException(nameof(timer));
      this.runInBackground = runInBackground ?? throw new ArgumentNullException(nameof(runInBackground));
    }

    /// <summary>Raised after a backup was written or failed (maybe on a background thread).</summary>
    public event Action Changed;

    #region SETTINGS
    /// <summary>Back up my data every day. On unless turned off.</summary>
    public bool IsOn => Read(OnKey) != "Off";

    /// <summary>The default folder: %USERPROFILE%\mdsho-backups.</summary>
    public string DefaultFolder {
      get {
#if DEBUG
        return Path.Combine(this.profileFolder, AppConstants.BackupsDebugFolderName);
#else
        return Path.Combine(this.profileFolder, AppConstants.BackupsFolderName);
#endif
      }
    }

    /// <summary>The folder the backups go to.</summary>
    public string Folder {
      get {
        string saved = Read(FolderKey);
        return IsDefault(saved) ? DefaultFolder : saved;
      }
    }

    /// <summary>How many regular backups of this PC are kept.</summary>
    public int Keep => ValidKeep(int.TryParse(Read(KeepKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out int keep) ? keep : DefaultKeep);

    /// <summary>When the last regular backup was written, or null.</summary>
    public DateTimeOffset? LastBackup {
      get {
        return DateTimeOffset.TryParse(Read(LastTimeKey), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset t) ? t : null;
      }
    }

    /// <summary>"Last backup: today 09:12", "yesterday 09:12", "15 Nov 2026 09:12" or "Never".</summary>
    public string LastBackupText {
      get {
        DateTimeOffset? last = LastBackup;
        if (last == null) {
          return "Last backup: Never";
        }
        DateTime local = TimeZoneInfo.ConvertTime(last.Value, this.clock.LocalTimeZone).DateTime;
        DateTime today = this.clock.GetLocalNow().Date;
        string time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (local.Date == today) {
          return "Last backup: today " + time;
        }
        if (local.Date == today.AddDays(-1)) {
          return "Last backup: yesterday " + time;
        }
        return "Last backup: " + local.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
      }
    }

    /// <summary>
    /// "The last backup failed: reason." after a failure; "The last backup was saved on this PC, but not in OneDrive:
    /// reason." when only the copy in the sync place failed; null when all went well.
    /// </summary>
    public string LastErrorText {
      get {
        string reason = Read(LastErrorKey);
        if (!string.IsNullOrEmpty(reason)) {
          return "The last backup failed: " + reason + ".";
        }
        string sync = Read(LastSyncErrorKey);
        return string.IsNullOrEmpty(sync) ? null : "The last backup was saved on this PC, but not in " + sync + ".";
      }
    }

    /// <summary>Keep my backups in the sync place too. Off unless turned on; saved at once.</summary>
    public bool KeepInSyncPlace {
      get => Read(KeepInSyncPlaceKey) == "On";
      set {
        DataStore.AppSettings.Set(KeepInSyncPlaceKey, value ? "On" : "Off");
        if (!value) {
          DataStore.AppSettings.Set(LastSyncErrorKey, "");
        }
        AppLog.Information("Backups in the sync place set to {On}", value ? "on" : "off");
        Changed?.Invoke();
      }
    }

    /// <summary>The sync place while sync is on, else null (SyncService.CurrentStore; SyncService sets it).</summary>
    public Func<ISyncStore> SyncStore { get; set; }

    /// <summary>How long a copy waits for the sync place to answer (like sync's limit for a folder that hangs).</summary>
    public TimeSpan SyncPlaceReachLimit { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a copy to the sync place, or reading its list of backups, may take before it is given up.</summary>
    public TimeSpan SyncPlaceCopyLimit { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>The name of a sync place for the user: "Sync folder", "Google Drive" or "OneDrive".</summary>
    public static string SyncPlaceName(string kind) {
      return kind == SyncKinds.Folder ? "Sync folder" : SyncKinds.DisplayName(kind);
    }

    /// <summary>Saves the settings (Apply in Settings). The default folder is saved as no value, so it follows the profile folder.</summary>
    public void Save(bool on, string folder, int keep) {
      DataStore.AppSettings.Set(OnKey, on ? "On" : "Off");
      DataStore.AppSettings.Set(FolderKey, IsDefault(folder) ? "" : folder);
      DataStore.AppSettings.Set(KeepKey, ValidKeep(keep).ToString(CultureInfo.InvariantCulture));
      AppLog.Information("Backups set to {On}, keeping {Keep}", on ? "on" : "off", ValidKeep(keep));
    }

    /// <summary>The folder Restore's Browse... dialog opens in: the backup folder when it exists, else null.</summary>
    public string ImportStartFolder() {
      string folder = Folder;
      return Directory.Exists(folder) ? folder : null;
    }

    /// <summary>
    /// The newest backup (regular or before an upgrade) of this PC in the backup folder, else the newest of any PC, else
    /// null. Used when the database can't be opened: then the saved folder can't be read either and the default is used.
    /// </summary>
    public string LatestBackup() {
      string[] backups = new[] { Folder, DefaultFolder }.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists)
        .SelectMany(folder => Directory.GetFiles(folder, "MDSHO-backup-*.zip"))
        .OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
      string mine = "MDSHO-backup-" + this.pc + "-";
      return backups.FirstOrDefault(f => Path.GetFileName(f).StartsWith(mine, StringComparison.OrdinalIgnoreCase)) ?? backups.FirstOrDefault();
    }
    #endregion SETTINGS

    #region BACKING UP
    /// <summary>Checks now, then every hour, each check in the background.</summary>
    public void Start() {
      this.running = true;
      this.runInBackground(() => RunIfDue());
      Arm();
    }

    /// <summary>Stops the hourly check.</summary>
    public void Stop() {
      this.running = false;
      this.timer.Stop();
    }

    private void Arm() {
      this.timer.Start(CheckEvery, () => {
        if (!this.running) {
          return;
        }
        this.runInBackground(() => RunIfDue());
        Arm();
      });
    }

    /// <summary>
    /// Writes a backup when one is due: backups on, the last one 24 hours old or more (or none), and the data changed.
    /// Returns true when a file was written. Never throws: a failure is saved for Settings and logged.
    /// </summary>
    public bool RunIfDue() {
      return RunIfChanged(true);
    }

    /// <summary>
    /// When MDSHO exits (or Windows signs out): writes a backup when backups are on and the data changed since the last
    /// one, whatever its age. Returns true when a file was written. Never throws: a failure is saved for Settings and logged.
    /// </summary>
    public bool RunOnExit() {
      return RunIfChanged(false);
    }

    private bool RunIfChanged(bool dailyOnly) {
      lock (this.writing) {
        string folder = null;
        try {
          if (!IsOn) {
            return false;
          }
          DateTimeOffset? last = LastBackup;
          if (dailyOnly && last != null && this.clock.GetUtcNow() - last.Value < DueAfter) {
            return false;
          }
          string hash = DataExporter.DataHash();
          if (hash == Read(LastHashKey)) {
            return false;
          }
          folder = Folder;
          int keep = Keep;
          string path = Write(folder, keep, hash);
          if (dailyOnly) {
            CopyToSyncPlace(path, keep);
          } else {
            // At exit there is no later: copy now, within the time limit for a place that hangs.
            CopyNow(path, keep, SyncPlaceReachLimit);
          }
          return true;
        } catch (Exception ex) {
          Failed(ex, folder ?? Folder);
          return false;
        }
      }
    }

    /// <summary>Back up now (Settings): writes a backup at once, even with no change, to the folder given (else the saved
    /// one). Returns false after a failure, which is saved for Settings and logged.</summary>
    public bool BackUpNow(string folder = null, int? keep = null) {
      lock (this.writing) {
        folder ??= Folder;
        try {
          int count = ValidKeep(keep ?? Keep);
          CopyToSyncPlace(Write(folder, count, DataExporter.DataHash()), count);
          return true;
        } catch (Exception ex) {
          Failed(ex, folder);
          return false;
        }
      }
    }

    /// <summary>
    /// Before a database upgrade: backs up the old data, whatever the on/off setting. Returns the file, or null when no
    /// upgrade is due or the backup failed (logged; MDSHO starts anyway). These files are never deleted by MDSHO.
    /// </summary>
    public string BackUpBeforeUpgrade() {
      lock (this.writing) {
        try {
          int? from = DataStore.VersionBeforeUpgrade();
          if (from == null) {
            return null;
          }
          string folder = Folder;
          EnsureFolder(folder);
          string path = Path.Combine(folder, BackupFiles.UpgradeName(this.pc, this.appVersion, this.clock.GetLocalNow().DateTime));
          DataExporter.Export(path, new ExportOptions { PcName = this.machineName, BeforeUpgrade = true });
          AppLog.Information("Backup before the database upgrade from version {Version} written to {Path}", from.Value, path);
          return path;
        } catch (Exception ex) {
          AppLog.Error(ex, "The backup before the database upgrade failed; MDSHO starts anyway");
          return null;
        }
      }
    }

    /// <summary>
    /// Before this PC joins sync: backs up its data to the backup folder, whatever the on/off setting, as
    /// MDSHO-backup-PC-before-sync-....zip, which MDSHO never deletes. Returns the file, or null after a failure (saved
    /// for Settings and logged).
    /// </summary>
    public string BackUpForSync() {
      lock (this.writing) {
        string folder = Folder;
        try {
          EnsureFolder(folder);
          string path = Path.Combine(folder, BackupFiles.SyncName(this.pc, this.clock.GetLocalNow().DateTime));
          DataExporter.Export(path, new ExportOptions { PcName = this.machineName });
          AppLog.Information("Backup before joining sync written to {Path}", path);
          return path;
        } catch (Exception ex) {
          Failed(ex, folder);
          return null;
        }
      }
    }

    // Writes a regular backup and returns its file.
    private string Write(string folder, int keep, string hash) {
      EnsureFolder(folder);
      string path = Path.Combine(folder, BackupFiles.RegularName(this.pc, this.clock.GetLocalNow().DateTime));
      DataExporter.Export(path, new ExportOptions { PcName = this.machineName });
      DataStore.AppSettings.Set(LastTimeKey, this.clock.GetUtcNow().ToString("o", CultureInfo.InvariantCulture));
      DataStore.AppSettings.Set(LastHashKey, hash);
      DataStore.AppSettings.Set(LastErrorKey, "");
      AppLog.Information("Backup written to {Path}", path);
      DeleteOld(folder, keep);
      Changed?.Invoke();
      return path;
    }

    // Deletes the oldest regular backups of this PC past the keep count. Other files are never touched. A delete that
    // fails (an antivirus blocking it, say) is only logged: the new backup is written, so it isn't a failed backup.
    private void DeleteOld(string folder, int keep) {
      string[] mine = Directory.GetFiles(folder).Select(Path.GetFileName).Where(n => BackupFiles.IsRegularOf(this.pc, n))
        .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
      foreach (string name in mine.Take(Math.Max(0, mine.Length - keep))) {
        try {
          File.Delete(Path.Combine(folder, name));
          AppLog.Information("Old backup deleted: {Name}", name);
        } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
          AppLog.Warning(ex, "An old backup could not be deleted: {Name}", name);
        }
      }
    }

    #region SYNC PLACE
    /// <summary>
    /// Copies a backup to this PC's backups folder in the sync place, in the background, when the setting and sync are on.
    /// A failure is logged and shown in Settings; the local backup stays.
    /// </summary>
    public void CopyToSyncPlace(string path) {
      CopyToSyncPlace(path, Keep);
    }

    private void CopyToSyncPlace(string path, int keep) {
      if (path == null || !KeepInSyncPlace || SyncStore?.Invoke() == null) {
        return;
      }
      this.runInBackground(() => CopyNow(path, keep, SyncPlaceCopyLimit));
    }

    // The copy itself: the place must answer within SyncPlaceReachLimit, the copy and keeping within the limit given.
    private void CopyNow(string path, int keep, TimeSpan limit) {
      string where = "the sync place";
      try {
        if (path == null || !KeepInSyncPlace) {
          return;
        }
        ISyncStore store = SyncStore?.Invoke();
        if (store == null) {
          return;
        }
        where = store.Kind == SyncKinds.Folder ? "the sync folder" : SyncKinds.DisplayName(store.Kind);
        string device = DeviceIdentity.Id;
        string name = Path.GetFileName(path);
        byte[] bytes = File.ReadAllBytes(path);
        if (!Within(() => store.IsReachable(), SyncPlaceReachLimit)) {
          throw new SyncStoreException("The sync place can't be reached.");
        }
        Within(() => {
          store.Write(device, SyncPlaceFolder + "/" + name, bytes);
          DeleteOldInSyncPlace(store, device, keep);
          return true;
        }, limit);
        DataStore.AppSettings.Set(LastSyncErrorKey, "");
        AppLog.Information("Backup kept in {Where}: {Name}", where, name);
      } catch (Exception ex) {
        string reason = ex is TimeoutException ? "it did not answer in time" : ex is SyncStoreException ? "it can't be reached" : FailureReason(ex, where);
        AppLog.Warning(ex, "The backup could not be kept in {Where}: {Reason}", where, reason);
        try {
          DataStore.AppSettings.Set(LastSyncErrorKey, where + ": " + reason);
        } catch (Exception saveEx) {
          AppLog.Warning(saveEx, "The backup failure could not be saved");
        }
      }
      Changed?.Invoke();
    }

    // Runs the work on its own thread and waits at most the limit: a place that hangs is given up, never waited on.
    private static bool Within(Func<bool> work, TimeSpan limit) {
      Task<bool> task = Task.Run(work);
      try {
        if (!task.Wait(limit)) {
          // Observed, so a late failure is no unobserved task exception.
          task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
          throw new TimeoutException("The sync place did not answer in " + limit.TotalSeconds + " s.");
        }
      } catch (AggregateException ex) when (ex.InnerExceptions.Count == 1) {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
      }
      return task.Result;
    }

    // Deletes the oldest regular backups of this PC in the sync place past the keep count; a failed delete is only logged.
    private void DeleteOldInSyncPlace(ISyncStore store, string device, int keep) {
      string[] mine = store.List(device, SyncPlaceFolder).Select(f => f.Name).Where(n => BackupFiles.IsRegularOf(this.pc, n))
        .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
      foreach (string name in mine.Take(Math.Max(0, mine.Length - keep))) {
        try {
          store.Delete(device, SyncPlaceFolder + "/" + name);
          AppLog.Information("Old backup deleted from the sync place: {Name}", name);
        } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
          AppLog.Warning(ex, "An old backup could not be deleted from the sync place: {Name}", name);
        }
      }
    }
    #endregion SYNC PLACE

    #region RESTORE POINTS
    /// <summary>
    /// Every backup that can be restored, newest first: the backups in this PC's backup folder and, when sync is on, the
    /// backups of every PC in the sync place. Reads the sync place, so call it off the UI thread. Never throws for the
    /// sync place: when it can't be read, <see cref="RestorePointList.Note"/> says so and this PC's backups are listed.
    /// </summary>
    public RestorePointList RestorePoints() {
      List<RestorePoint> points = new List<RestorePoint>();
      foreach (string folder in new[] { Folder, DefaultFolder }.Distinct(StringComparer.OrdinalIgnoreCase)) {
        try {
          if (!Directory.Exists(folder)) {
            continue;
          }
          foreach (FileInfo file in new DirectoryInfo(folder).GetFiles("*.zip")) {
            if (BackupFiles.TryParse(file.Name, out string pcName, out DateTime time)) {
              points.Add(new RestorePoint(time, pcName, RestorePoint.ThisPc, file.Name, file.FullName, file.Length, null));
            }
          }
        } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
          AppLog.Warning(ex, "The backups in {Folder} could not be listed", folder);
        }
      }
      string note = null;
      ISyncStore store = null;
      try {
        store = SyncStore?.Invoke();
      } catch (Exception ex) {
        AppLog.Warning(ex, "The sync place could not be found");
      }
      if (store != null) {
        string where = SyncPlaceName(store.Kind);
        try {
          if (!Within(() => store.IsReachable(), SyncPlaceReachLimit)) {
            throw new SyncStoreException("The sync place can't be reached.");
          }
          List<RestorePoint> inPlace = null;
          Within(() => {
            inPlace = SyncPlacePoints(store, where);
            return true;
          }, SyncPlaceCopyLimit);
          points.AddRange(inPlace);
        } catch (Exception ex) {
          AppLog.Warning(ex, "The backups in {Where} could not be listed", where);
          note = where + " can't be reached, so only the backups on this PC are shown.";
        }
      }
      RestorePointList list = new RestorePointList { Note = note };
      list.Points.AddRange(points.OrderByDescending(p => p.Time).ThenBy(p => p.IsOnThisPc ? 0 : 1).ThenBy(p => p.Pc, StringComparer.OrdinalIgnoreCase));
      return list;
    }

    private static List<RestorePoint> SyncPlacePoints(ISyncStore store, string where) {
      List<RestorePoint> points = new List<RestorePoint>();
      foreach (string device in store.Devices()) {
        foreach (SyncStoreFile file in store.List(device, SyncPlaceFolder)) {
          if (BackupFiles.TryParse(file.Name, out string pcName, out DateTime time)) {
            string path = SyncPlaceFolder + "/" + file.Name;
            points.Add(new RestorePoint(time, pcName, where, file.Name, null, file.Size, () => store.Read(device, path)));
          }
        }
      }
      return points;
    }
    #endregion RESTORE POINTS

    private void Failed(Exception ex, string folder) {
      string reason = FailureReason(ex, folder);
      AppLog.Warning(ex, "Backup failed: {Reason}", reason);
      try {
        DataStore.AppSettings.Set(LastErrorKey, reason);
      } catch (Exception saveEx) {
        AppLog.Warning(saveEx, "The backup failure could not be saved");
      }
      Changed?.Invoke();
    }

    /// <summary>A short reason for Settings, without the final full stop.</summary>
    public static string FailureReason(Exception ex, string folder) {
      if (ex is FolderNotFoundException) {
        return "the folder " + folder + " can't be found";
      }
      // Access denied, also from Controlled folder access and antivirus ransomware shields.
      if (ex is UnauthorizedAccessException || (ex is IOException && (ex.HResult == unchecked((int)0x80070005) ||
          ex.HResult == unchecked((int)0x800700E1) || ex.HResult == unchecked((int)0x800700E2)))) {
        return "your antivirus or Windows blocked MDSHO from writing to " + folder + ". Allow MDSHO there, or pick another folder";
      }
      // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL
      if (ex is IOException && (ex.HResult == unchecked((int)0x80070070) || ex.HResult == unchecked((int)0x80070027))) {
        return "the disk is full";
      }
      return ex.Message.Trim().TrimEnd('.');
    }

    // Creates the folder when needed; a folder that can't be made (a missing drive, say) "can't be found".
    private static void EnsureFolder(string folder) {
      if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) {
        throw new FolderNotFoundException();
      }
      if (Directory.Exists(folder)) {
        return;
      }
      try {
        Directory.CreateDirectory(folder);
      } catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is NotSupportedException) {
        throw new FolderNotFoundException(ex);
      }
    }

    private sealed class FolderNotFoundException : Exception {
      public FolderNotFoundException() : base("The backup folder can't be found.") { }
      public FolderNotFoundException(Exception inner) : base("The backup folder can't be found.", inner) { }
    }
    #endregion BACKING UP

    private static int ValidKeep(int keep) {
      return KeepChoices.Contains(keep) ? keep : DefaultKeep;
    }

    // No folder, the default, or an old default (so a later default applies). Full paths, ignoring case.
    private bool IsDefault(string folder) {
      if (string.IsNullOrWhiteSpace(folder) || SameFolder(folder, DefaultFolder)) {
        return true;
      }
      foreach (string parent in new[] { this.profileFolder, this.documentsFolder }) {
        if (!string.IsNullOrEmpty(parent) && AppConstants.OldBackupsFolderNames.Any(name => SameFolder(folder, Path.Combine(parent, name)))) {
          return true;
        }
      }
      return false;
    }

    private static bool SameFolder(string a, string b) {
      if (string.IsNullOrWhiteSpace(a)) {
        return true;
      }
      return string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
    }

    // A setting, or null when it can't be read (an old database without AppSettings, say).
    private static string Read(string key) {
      try {
        return DataStore.AppSettings.Get(key);
      } catch (Exception ex) {
        AppLog.Warning(ex, "The backup setting {Key} could not be read", key);
        return null;
      }
    }
  }

  /// <summary>Backup file names: MDSHO-backup-PC-yyyy-MM-dd-HHmmss.zip and MDSHO-backup-PC-before-1.12.0-yyyy-MM-dd-HHmmss.zip.</summary>
  public static class BackupFiles {
    private const string Stamp = "yyyy-MM-dd-HHmmss";

    /// <summary>The PC name with only letters, digits, - and _ (others become _); "PC" when empty.</summary>
    public static string SafePcName(string name) {
      return FileNames.SafePcName(name);
    }

    /// <summary>The name of a regular backup.</summary>
    public static string RegularName(string pc, DateTime local) {
      return "MDSHO-backup-" + pc + "-" + local.ToString(Stamp, CultureInfo.InvariantCulture) + ".zip";
    }

    /// <summary>The name of the backup before a database upgrade to <paramref name="version"/>.</summary>
    public static string UpgradeName(string pc, string version, DateTime local) {
      return "MDSHO-backup-" + pc + "-before-" + version + "-" + local.ToString(Stamp, CultureInfo.InvariantCulture) + ".zip";
    }

    /// <summary>The name of the backup made before this PC joins sync.</summary>
    public static string SyncName(string pc, DateTime local) {
      return "MDSHO-backup-" + pc + "-before-sync-" + local.ToString(Stamp, CultureInfo.InvariantCulture) + ".zip";
    }

    private static readonly Regex AnyBackup = new Regex(@"^MDSHO-backup-(?<pc>.+?)-(?:before-.+?-)?(?<time>\d{4}-\d{2}-\d{2}-\d{6})\.zip$",
      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Any MDSHO backup name (regular, before an upgrade, before sync): the PC in it and its local time.</summary>
    public static bool TryParse(string fileName, out string pc, out DateTime local) {
      pc = null;
      local = default;
      Match match = AnyBackup.Match(fileName ?? "");
      if (!match.Success || !DateTime.TryParseExact(match.Groups["time"].Value, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out local)) {
        return false;
      }
      pc = match.Groups["pc"].Value;
      return true;
    }

    /// <summary>True only for a regular backup of this PC with exactly that pattern.</summary>
    public static bool IsRegularOf(string pc, string fileName) {
      return Regex.IsMatch(fileName ?? "", "^MDSHO-backup-" + Regex.Escape(pc) + @"-\d{4}-\d{2}-\d{2}-\d{6}\.zip$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
  }

  /// <summary>A backup the Restore window lists: when, which PC made it, where it is and its size.</summary>
  public sealed class RestorePoint {
    /// <summary>Where for a backup in this PC's backup folder.</summary>
    public const string ThisPc = "This PC";

    private readonly Func<byte[]> read;

    internal RestorePoint(DateTime time, string pc, string where, string fileName, string localPath, long? size, Func<byte[]> read) {
      Time = time;
      Pc = pc;
      Where = where;
      FileName = fileName;
      LocalPath = localPath;
      Size = size;
      this.read = read;
    }

    /// <summary>When it was made (local time, from its name).</summary>
    public DateTime Time { get; }
    /// <summary>"15 Nov 2026 09:12".</summary>
    public string WhenText => Time.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
    /// <summary>The PC that made it, as in its name.</summary>
    public string Pc { get; }
    /// <summary>"This PC", "Sync folder", "Google Drive" or "OneDrive".</summary>
    public string Where { get; }
    /// <summary>The zip's size in bytes, or null when not known.</summary>
    public long? Size { get; }
    /// <summary>"340 KB", "12.4 MB" or "1.5 GB"; empty when not known.</summary>
    public string SizeText => TextOfSize(Size);

    /// <summary>A size in bytes as <see cref="SizeText"/> shows it.</summary>
    public static string TextOfSize(long? bytes) {
      if (bytes == null) {
        return "";
      }
      // Whole KB, rounded up; from 1 MB one decimal. What would round to 1024 of a unit is 1 of the next.
      long kb = (bytes.Value + 1023) / 1024;
      if (kb < 1024) {
        return kb.ToString(CultureInfo.InvariantCulture) + " KB";
      }
      double mb = bytes.Value / (1024.0 * 1024.0);
      return mb < 1023.95
        ? mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB"
        : (mb / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
    }

    /// <summary>The file name.</summary>
    public string FileName { get; }
    /// <summary>The file on this PC, or null for one in the sync place.</summary>
    public string LocalPath { get; }
    /// <summary>True for a backup in this PC's backup folder.</summary>
    public bool IsOnThisPc => LocalPath != null;

    /// <summary>The zip's bytes (reads the sync place for one there; call it off the UI thread).</summary>
    public byte[] ReadBytes() {
      if (LocalPath != null) {
        return File.ReadAllBytes(LocalPath);
      }
      return this.read() ?? throw new FileNotFoundException("The backup is no longer in " + Where + ".", FileName);
    }

    /// <summary>A file to restore from: the file itself on this PC, or a copy in <paramref name="tempFolder"/>.</summary>
    public string LocalFile(string tempFolder) {
      if (LocalPath != null) {
        return LocalPath;
      }
      Directory.CreateDirectory(tempFolder);
      string path = Path.Combine(tempFolder, FileName);
      File.WriteAllBytes(path, ReadBytes());
      return path;
    }
  }

  /// <summary>The restore points and, when the sync place could not be read, why only this PC's backups are shown.</summary>
  public sealed class RestorePointList {
    /// <summary>The backups, newest first.</summary>
    public List<RestorePoint> Points { get; } = new List<RestorePoint>();
    /// <summary>Null, or "OneDrive can't be reached, so only the backups on this PC are shown."</summary>
    public string Note { get; set; }
  }

  /// <summary>The question Restore asks once before it replaces this PC's data.</summary>
  public static class RestoreQuestion {
    /// <summary>"Restore the data from HOMEPC, 15 Nov 2026 09:12: 4 panels, 2 clones, 52 buttons?" and what happens.</summary>
    public static string Text(ExportManifest manifest, TimeZoneInfo zone) {
      DateTime when = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(manifest.ExportedAtUtc, DateTimeKind.Utc), zone);
      string date = when.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
      string from = string.IsNullOrEmpty(manifest.PcName) ? date : manifest.PcName + ", " + date;
      return "Restore the data from " + from + ": " + Count(manifest.Counts.Windows, "panel") + ", " + Count(manifest.Counts.Clones, "clone") + ", " +
        Count(manifest.Counts.Shortcuts, "button") + "?\n\n" +
        "This replaces all panels and buttons on this PC with the ones in this file. A backup of your current data is saved first, then MDSHO restarts.";
    }

    private static string Count(int count, string what) {
      return count + " " + what + (count == 1 ? "" : "s");
    }
  }
}
