using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MDSHO.Common;
using MDSHO.Data;

namespace MDSHO.ViewModels {

  /// <summary>Where sync stands, for the status line in Settings.</summary>
  public enum SyncState {
    /// <summary>Sync is off.</summary>
    Off,
    /// <summary>A round is running.</summary>
    Syncing,
    /// <summary>The last round worked.</summary>
    UpToDate,
    /// <summary>The folder could not be reached; changes wait.</summary>
    Unreachable,
    /// <summary>Another PC has a newer MDSHO.</summary>
    NewerPc,
    /// <summary>The sync location is used by another kind of sync (a folder sync found a OneDrive one, ...).</summary>
    OtherKind
  }

  /// <summary>Watches the sync folder for files other PCs write (a FileSystemWatcher in the app; tests fake it).</summary>
  public interface ISyncFolderWatcher {
    /// <summary>
    /// Starts watching <paramref name="folder"/> and its subfolders; <paramref name="changed"/> gets each full path (on any
    /// thread), and the folder itself when Windows stopped telling changes (the folder went away).
    /// </summary>
    void Watch(string folder, Action<string> changed);
    /// <summary>Stops watching.</summary>
    void Stop();
    /// <summary>True while Windows tells the changes of the folder.</summary>
    bool IsWatching { get; }
  }

  /// <summary>What Connect did.</summary>
  public sealed class SyncConnect {
    /// <summary>True when this PC is connected now.</summary>
    public bool Ok { get; set; }
    /// <summary>The account it is connected with ("" when not known).</summary>
    public string Account { get; set; } = "";
    /// <summary>Why it did not work, for the red line.</summary>
    public string Error { get; set; }
  }

  /// <summary>What turning sync on did.</summary>
  public sealed class SyncJoin {
    /// <summary>True when sync is on now.</summary>
    public bool Ok { get; set; }
    /// <summary>The backup made first.</summary>
    public string BackupPath { get; set; }
    /// <summary>Why it could not be turned on, for the user.</summary>
    public string Error { get; set; }
  }

  /// <summary>A row of the table of other PCs.</summary>
  public sealed class SyncPeerRow {
    /// <summary>The PC's name.</summary>
    public string Name { get; set; }
    /// <summary>"Today 08:41", "Yesterday 08:41", "3 days ago" or a date.</summary>
    public string LastSync { get; set; }
    /// <summary>Its MDSHO version.</summary>
    public string Version { get; set; }
  }

  /// <summary>
  /// Keeps the user's shortcuts in sync with their other PCs through a folder, Google Drive or OneDrive. Sync runs when
  /// something changes, never on a timer while all is quiet: at start, about 2 seconds after a change is saved here,
  /// when another PC writes to the sync folder, on Sync now and at exit. Google Drive and OneDrive can't tell MDSHO about
  /// changes, so they are checked (cheaply: nothing is downloaded when nothing is new) at start, when the PC wakes or
  /// unlocks, and on Bring panels to front. A round that can't reach the sync place tries again with a growing wait.
  /// Rounds run in the background, never on the UI thread. Turning sync on makes a backup first, then a plain merge.
  /// Turning it off only stops it: this PC keeps everything and the sync place is not touched.
  /// </summary>
  public sealed class SyncService {
    /// <summary>How long after a change a round starts; more changes in that time push it back.</summary>
    public static readonly TimeSpan ChangeWait = TimeSpan.FromSeconds(2);
    /// <summary>The first wait before trying again when the sync place can't be reached; it doubles each time.</summary>
    public static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(30);
    /// <summary>The longest wait between tries.</summary>
    public static readonly TimeSpan LongestRetry = TimeSpan.FromMinutes(15);

    private readonly TimeProvider clock;
    private readonly string appVersion;
    private readonly IOneShotTimer timer;
    private readonly Action<Action> runInBackground;
    private readonly BackupService backups;
    private readonly Func<ISet<long>> editing;
    private readonly Action<SyncResult> applied;
    private readonly Action<string, string> fixLink;
    private readonly Func<SyncOptions, SyncResult> run;
    private readonly Func<SyncPanelPlace> newPanelPlace;
    private readonly object gate = new object();
    private bool running;
    // The change stamp of what the last round that reached the sync place sent: another one means something here waits.
    private volatile string lastStamp;
    // Set when MDSHO exits: no other round starts, and the running one can be stopped.
    private volatile bool exiting;
    private volatile SyncStop roundStop;
    // What the other PCs had written when the last good round started (OthersStampOf).
    private string othersStamp;
    // The rounds StartRound runs: one at a time, and one more after it when something came in meanwhile.
    private readonly object flags = new object();
    private bool roundBusy;
    private bool again;
    private bool againForced;
    private bool waitForced;
    private bool savedDuringRound;
    private bool retryArmed;
    // Why the waiting round and the round after the running one run, for the log ("save here", "folder change", ...).
    private readonly SortedSet<string> waitWhy = new SortedSet<string>(StringComparer.Ordinal);
    private readonly SortedSet<string> againWhy = new SortedSet<string>(StringComparer.Ordinal);
    // The status last written to the log, so each change is logged once.
    private SyncState? loggedState;
    private TimeSpan retryDelay = FirstRetry;
    private string watched;
    // True on the thread running a round: its own saves start nothing.
    [ThreadStatic] private static bool inRound;
    private SyncState state = SyncState.Off;
    private List<SyncPeer> peers = new List<SyncPeer>();
    private string newerPc;
    private string kind = SyncKinds.Folder;
    private string otherKind;
    // The running round's progress: items done and in all, and the first report: how many and when.
    private int progressDone;
    private int progressFirst;
    private int progressTotal;
    private DateTimeOffset progressStart;
    private int shownPercent = -1;

    /// <summary>A round with more items than this shows a percent; a smaller one only "Syncing...".</summary>
    public const int BigRound = 20;

    /// <param name="clock">The time.</param>
    /// <param name="appVersion">This MDSHO's version, written to the index.</param>
    /// <param name="timer">Calls back for the next check.</param>
    /// <param name="runInBackground">Runs a round (Task.Run in the app).</param>
    /// <param name="backups">Makes the backup before joining.</param>
    /// <param name="editing">The buttons whose note, comment or snippet window is open (may be called on any thread).</param>
    /// <param name="applied">Gets the result of a round that changed this PC's data (on the round's thread).</param>
    /// <param name="fixLink">Points a .lnk file at a target on this PC, or null.</param>
    /// <param name="run">Runs one round (SyncEngine.Run; tests replace it).</param>
    /// <param name="newPanelPlace">Where panels from other PCs open (may be called on any thread), or null.</param>
    public SyncService(TimeProvider clock, string appVersion, IOneShotTimer timer, Action<Action> runInBackground, BackupService backups,
      Func<ISet<long>> editing, Action<SyncResult> applied, Action<string, string> fixLink = null, Func<SyncOptions, SyncResult> run = null,
      Func<SyncPanelPlace> newPanelPlace = null) {
      this.run = run ?? SyncEngine.Run;
      this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
      this.appVersion = appVersion;
      this.timer = timer ?? throw new ArgumentNullException(nameof(timer));
      this.runInBackground = runInBackground ?? throw new ArgumentNullException(nameof(runInBackground));
      this.backups = backups;
      this.editing = editing ?? (() => new HashSet<long>());
      this.applied = applied;
      this.fixLink = fixLink;
      StoreFor = DefaultStore;
      this.newPanelPlace = newPanelPlace;
      // Backups kept in the sync place go through the store of the moment.
      if (backups != null) {
        backups.SyncStore = CurrentStore;
      }
    }

    /// <summary>
    /// How long exit and turning on wait for the folder (and exit for a round already running). Past it they give up and
    /// log it: a folder that hangs (a cloud drive offline, a network drive asleep) never keeps MDSHO or Windows from closing.
    /// </summary>
    public TimeSpan WaitLimit { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long after a change a round starts (<see cref="ChangeWait"/>; the sync lab can change it).</summary>
    public TimeSpan ChangeDelay { get; set; } = ChangeWait;

    /// <summary>Watches the sync folder for other PCs' changes, or null (the app sets it).</summary>
    public ISyncFolderWatcher FolderWatcher { get; set; }

    /// <summary>
    /// Waits before trying again after a problem: a timer apart from the wait after a change, so a retry never replaces
    /// it (the app sets one; null uses the change timer).
    /// </summary>
    public IOneShotTimer RetryTimer { get; set; }

    private IOneShotTimer Retry => RetryTimer ?? this.timer;

    /// <summary>What the other PCs wrote to a sync place, as a short text (SyncEngine.OthersStamp; tests replace it).</summary>
    public Func<ISyncStore, string> OthersStampOf { get; set; } = store => SyncEngine.OthersStamp(store, DeviceIdentity.Id);

    /// <summary>
    /// The sync location for a kind and the folder setting (may be called on any thread): a folder store, or the app's
    /// Google Drive or OneDrive store; null when that cloud is not connected.
    /// </summary>
    public Func<string, string, ISyncStore> StoreFor { get; set; }

    /// <summary>The OAuth provider of a cloud kind (OAuthProviders.For, with the IDs in SyncClients; tests replace it).</summary>
    public Func<string, OAuthProvider> ProviderFor { get; set; } = OAuthProviders.For;

    /// <summary>The OAuth client of a provider (tests give it a fake network).</summary>
    public Func<OAuthProvider, OAuthClient> ClientFor { get; set; } = p => new OAuthClient(p);

    /// <summary>The network of the cloud stores; null uses the real one (tests give a fake).</summary>
    public System.Net.Http.HttpMessageHandler CloudHandler { get; set; }

    private readonly Dictionary<string, ISyncStore> cloudStores = new Dictionary<string, ISyncStore>(StringComparer.Ordinal);

    // A folder store, or the cached Google Drive or OneDrive store of this PC's connection (null when not connected).
    private ISyncStore DefaultStore(string kind, string folder) {
      if (kind == SyncKinds.Folder) {
        return new FolderSyncStore(folder);
      }
      if (!IsSetUp(kind) || !IsConnected(kind)) {
        return null;
      }
      lock (this.cloudStores) {
        if (this.cloudStores.TryGetValue(kind, out ISyncStore known)) {
          return known;
        }
        OAuthClient client = ClientFor(ProviderFor(kind));
        CloudTokenSource tokens = new CloudTokenSource(client, () => SyncSettings.RefreshToken(kind), t => SyncSettings.SetRefreshToken(kind, t));
        CloudHttp http = new CloudHttp(kind, tokens, CloudHandler);
        ISyncStore store = kind == SyncKinds.GoogleDrive ? new GoogleDriveStore(http) : new OneDriveStore(http);
        this.cloudStores[kind] = store;
        return store;
      }
    }

    private void ForgetStore(string kind) {
      lock (this.cloudStores) {
        this.cloudStores.Remove(kind);
      }
    }

    /// <summary>
    /// The sync place while sync is on (may be called on any thread): the folder store, or the connected Google Drive or
    /// OneDrive store. Null when sync is off, the cloud is not connected, or another kind of sync uses the place.
    /// </summary>
    public ISyncStore CurrentStore() {
      if (!IsOn || this.state == SyncState.OtherKind) {
        return null;
      }
      try {
        return StoreFor?.Invoke(SyncSettings.Kind, SyncSettings.Folder);
      } catch (Exception ex) {
        AppLog.Warning(ex, "The sync place could not be found");
        return null;
      }
    }

    /// <summary>True for Folder, and for a cloud whose client ID is filled in (see SyncClients).</summary>
    public bool IsSetUp(string kind) => kind == SyncKinds.Folder || ProviderFor(kind)?.IsSetUp == true;

    /// <summary>True when this PC has a sign-in for the cloud.</summary>
    public bool IsConnected(string kind) {
      try {
        return kind != SyncKinds.Folder && SyncSettings.RefreshToken(kind) != null;
      } catch (Exception ex) {
        AppLog.Warning(ex, "The sync sign-in could not be read");
        return false;
      }
    }

    /// <summary>
    /// Connect...: signs in to Google Drive or OneDrive in the default browser (<paramref name="openBrowser"/>), keeps the
    /// refresh token on this PC (DPAPI) and the account for Settings. Never throws.
    /// </summary>
    public async System.Threading.Tasks.Task<SyncConnect> ConnectAsync(string kind, Action<string> openBrowser) {
      string name = SyncKinds.DisplayName(kind);
      OAuthProvider provider = kind == SyncKinds.Folder ? null : ProviderFor(kind);
      if (provider == null || !provider.IsSetUp) {
        return new SyncConnect { Error = name + " is not set up in this version of MDSHO yet." };
      }
      try {
        OAuthTokens tokens = await ClientFor(provider).SignInAsync(openBrowser, System.Threading.CancellationToken.None).ConfigureAwait(false);
        if (string.IsNullOrEmpty(tokens.RefreshToken)) {
          return new SyncConnect { Error = name + " did not allow MDSHO to stay signed in. Try Connect again." };
        }
        SyncSettings.SetRefreshToken(kind, tokens.RefreshToken);
        ForgetStore(kind);
        string account = "";
        try {
          account = (StoreFor?.Invoke(kind, SyncSettings.Folder) as ISyncAccount)?.Account() ?? "";
        } catch (IOException ex) {
          AppLog.Warning(ex, "The {Kind} account could not be read", name);
        }
        SyncSettings.SetAccount(kind, account);
        AppLog.Information("Connected to {Kind}", name);
        TellChanged();
        return new SyncConnect { Ok = true, Account = account };
      } catch (CloudSignInException ex) {
        AppLog.Warning(ex, "Signing in to {Kind} did not work", name);
        return new SyncConnect { Error = ex.Message };
      } catch (IOException ex) {
        AppLog.Warning(ex, "Signing in to {Kind} did not work", name);
        return new SyncConnect { Error = "Can't reach " + name + ". Check the connection and try again." };
      } catch (Exception ex) {
        // The browser could not be opened, the sign-in could not be kept on this PC, ...: said, never thrown.
        AppLog.Warning(ex, "Signing in to {Kind} did not work", name);
        return new SyncConnect { Error = "Connecting to " + name + " did not work: " + ex.Message };
      }
    }

    /// <summary>
    /// Disconnect: revokes the sign-in where the provider supports it (Google) and forgets it on this PC. Sync through that
    /// cloud stops. Never throws.
    /// </summary>
    public async System.Threading.Tasks.Task DisconnectAsync(string kind) {
      try {
        string token = SyncSettings.RefreshToken(kind);
        OAuthProvider provider = ProviderFor(kind);
        if (token != null && provider != null) {
          await ClientFor(provider).Revoke(token).ConfigureAwait(false);
        }
        SyncSettings.SetRefreshToken(kind, null);
        SyncSettings.SetAccount(kind, null);
        ForgetStore(kind);
        if (IsOn && SyncSettings.Kind == kind) {
          TurnOff();
        }
        AppLog.Information("Disconnected from {Kind}", SyncKinds.DisplayName(kind));
      } catch (Exception ex) {
        AppLog.Warning(ex, "Disconnecting from {Kind} did not finish", SyncKinds.DisplayName(kind));
      }
      TellChanged();
    }

    /// <summary>Whether a folder exists (Directory.Exists; tests replace it).</summary>
    public Func<string, bool> FolderExists { get; set; } = Directory.Exists;

    /// <summary>The place New panel uses on <paramref name="screen"/>: its centre, at the initial size.</summary>
    public static SyncPanelPlace CentreOf(ScreenInfo screen) {
      ScreenPoint centre = ScreenGeometry.CenterNewWindow(screen);
      return new SyncPanelPlace { ScreenDeviceName = screen.DeviceName ?? "", Left = (long)centre.X, Top = (long)centre.Y };
    }

    /// <summary>Raised when the state or the other PCs changed (maybe on a background thread).</summary>
    public event Action Changed;

    // The last IsOn read: a save checks it without touching the database.
    private volatile bool knownOn;

    /// <summary>True when sync is on with a folder.</summary>
    public bool IsOn {
      get {
        try {
          return this.knownOn = SyncSettings.IsOn;
        } catch (Exception ex) {
          AppLog.Warning(ex, "The sync setting could not be read");
          return this.knownOn = false;
        }
      }
    }

    // What the status shows from the settings. Read when the status changes (mostly on the round's thread), not when it
    // is shown: a read waits while the database is in use, and typing in a note would wait with it.
    private volatile bool statusRead;
    private DateTimeOffset? lastSync;
    private string statusFolder = "";

    private void ReadStatus() {
      _ = IsOn;
      try {
        this.lastSync = SyncSettings.LastTime;
        this.statusFolder = SyncSettings.Folder;
      } catch (Exception ex) {
        AppLog.Warning(ex, "The sync status could not be read");
      }
      this.statusRead = true;
    }

    private void TellChanged() {
      ReadStatus();
      Changed?.Invoke();
    }

    /// <summary>Where sync stands. Like the rest of the status, from memory (see <see cref="ReadStatus"/>).</summary>
    public SyncState State {
      get {
        if (!this.statusRead) {
          ReadStatus();
        }
        return !this.knownOn ? SyncState.Off : this.state == SyncState.Off ? SyncState.Syncing : this.state;
      }
    }

    #region RUNNING
    /// <summary>Syncs now when on, then listens for changes: saves here and the sync folder.</summary>
    public void Start() {
      this.running = true;
      DataChanges.Saved -= OnSaved;
      DataChanges.Saved += OnSaved;
      Watch();
      if (IsOn) {
        StartRound(true, "start");
      }
    }

    /// <summary>Stops listening for changes and drops a waiting round.</summary>
    public void Stop() {
      this.running = false;
      DataChanges.Saved -= OnSaved;
      this.timer.Stop();
      Retry.Stop();
      lock (this.flags) {
        this.retryArmed = false;
      }
      Watch();
    }

    // Watches the sync folder while running and on with a folder; else not. A watcher that stopped (the folder went
    // away) or never started (the folder wasn't there) starts again here, after a round that reached the folder.
    private void Watch() {
      if (FolderWatcher == null) {
        return;
      }
      try {
        string folder = this.running && IsOn && SyncSettings.Kind == SyncKinds.Folder ? SyncSettings.Folder : null;
        if (folder == this.watched && (folder == null || FolderWatcher.IsWatching)) {
          return;
        }
        FolderWatcher.Stop();
        if (this.watched != null && string.IsNullOrWhiteSpace(folder)) {
          AppLog.Information("Sync no longer watches the folder");
        }
        this.watched = null;
        if (!string.IsNullOrWhiteSpace(folder)) {
          FolderWatcher.Watch(folder, OnFolderChanged);
          this.watched = folder;
          AppLog.Information("Sync watches the folder {Folder}", folder);
        }
      } catch (Exception ex) {
        AppLog.Warning(ex, "The sync folder could not be watched");
      }
    }

    // Data was saved here (on any thread): a round after the short wait, unless the round itself saved it. While a
    // retry waits (the sync place can't be reached) the retry takes the change along: the growing wait goes on. It reads
    // nothing from the database here (the saver may still be in its transaction): it uses the last IsOn read.
    private void OnSaved() {
      if (inRound || !this.running || !this.knownOn) {
        return;
      }
      lock (this.flags) {
        if (this.roundBusy) {
          // The running round may have read the data before this save.
          this.savedDuringRound = true;
        }
        if (this.retryArmed) {
          return;
        }
      }
      Wait(false, "save here");
    }

    // A file changed in the sync folder (on any thread). This PC's own files, the backups and files still being written
    // start nothing. The folder itself: the watcher stopped (the folder went away), so a round finds out and the watcher
    // starts again once the folder is reachable.
    private void OnFolderChanged(string path) {
      try {
        string root = this.watched;
        if (!this.running || root == null || path == null) {
          return;
        }
        string relative = Path.GetRelativePath(root, path);
        if (relative == ".") {
          AppLog.Information("Sync no longer gets changes from the folder; a round checks it");
          Wait(true, "folder watcher stopped");
          return;
        }
        string[] parts = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
        // Only files in another PC's folder count (sync.json at the root is read by the next round anyway). A ".tmp" file
        // is renamed when written, and index.prev.json is the old index moved aside before the new one comes.
        string name = parts.Length > 0 ? parts[parts.Length - 1] : "";
        if (parts.Length < 2 || parts[0] == ".." || parts[0].StartsWith(".", StringComparison.Ordinal)
          || string.Equals(parts[0], DeviceIdentity.Id, StringComparison.OrdinalIgnoreCase)
          || string.Equals(parts[1], BackupService.SyncPlaceFolder, StringComparison.OrdinalIgnoreCase)
          || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
          || string.Equals(name, SyncFolder.PreviousName, StringComparison.OrdinalIgnoreCase)) {
          return;
        }
        Wait(true, "folder change");
      } catch (Exception ex) {
        AppLog.Warning(ex, "A change in the sync folder could not be handled");
      }
    }

    // A round after the short wait; a new change in it starts the wait again. Forced: the other PCs changed.
    private void Wait(bool forced, string why) {
      lock (this.flags) {
        this.waitForced |= forced;
        this.waitWhy.Add(why);
      }
      this.timer.Start(ChangeDelay, () => {
        bool f;
        string whyText;
        lock (this.flags) {
          f = this.waitForced;
          this.waitForced = false;
          whyText = string.Join(", ", this.waitWhy);
          this.waitWhy.Clear();
        }
        // The timer ends on the window's thread; the check reads the database.
        this.runInBackground(() => Due(f, whyText));
      });
    }

    // The wait ended: a round when forced, or when something synced changed here since the last round that reached the
    // sync place (a problem alone is no reason: a retry waits for the sync place, and a newer PC stays newer).
    private void Due(bool forced, string why) {
      if (!this.running || !IsOn) {
        return;
      }
      try {
        bool saved;
        lock (this.flags) {
          if (this.roundBusy) {
            this.again = true;
            this.againForced |= forced;
            this.againWhy.Add(why);
            return;
          }
          saved = this.savedDuringRound;
        }
        if (forced || saved || SyncEngine.ChangeStamp() != this.lastStamp) {
          StartRound(forced, why);
        }
      } catch (Exception ex) {
        AppLog.Warning(ex, "The sync check failed");
      }
    }

    // A round in the background, unless one runs: then one more after it. Why: for the log.
    private void StartRound(bool forced, string why) {
      lock (this.flags) {
        if (this.roundBusy) {
          this.again = true;
          this.againForced |= forced;
          this.againWhy.Add(why);
          return;
        }
        this.roundBusy = true;
        this.savedDuringRound = false;
      }
      this.runInBackground(() => {
        try {
          Round(why);
        } finally {
          bool more;
          bool moreForced;
          string moreWhy;
          lock (this.flags) {
            this.roundBusy = false;
            more = this.again;
            moreForced = this.againForced;
            moreWhy = string.Join(", ", this.againWhy);
            this.again = false;
            this.againForced = false;
            this.againWhy.Clear();
          }
          if (more) {
            Due(moreForced, moreWhy);
          }
        }
      });
    }

    /// <summary>
    /// Anything new from the other PCs? For Google Drive and OneDrive, which can't tell MDSHO (at wake, unlock and Bring
    /// panels to front). Cheap: a round only when another PC wrote since the last round. A failed check is quiet.
    /// <paramref name="why"/> ("wake", "unlock", "bring to front") goes in the log.
    /// </summary>
    public void CheckForChanges(string why = "check") {
      if (!this.running || !IsOn) {
        return;
      }
      this.runInBackground(() => {
        try {
          lock (this.flags) {
            if (this.roundBusy) {
              // The running round may have read the sync place before the other PC wrote: one more after it.
              this.again = true;
              this.againForced = true;
              this.againWhy.Add("check at " + why);
              AppLog.Information("Sync check ({Why}): a round runs; one more after it", why);
              return;
            }
          }
          ISyncStore store = CurrentStore();
          if (store == null) {
            return;
          }
          if (OthersStampOf(store) != this.othersStamp) {
            AppLog.Information("Sync check ({Why}): changes found", why);
            StartRound(true, "check at " + why);
          } else {
            AppLog.Information("Sync check ({Why}): nothing new", why);
          }
        } catch (Exception ex) {
          AppLog.Information("Sync check ({Why}) did not work: {Reason}", why, ex.Message);
        }
      });
    }

    // After a round: a problem tries again with a growing wait; a good round ends the tries.
    private void AfterRound() {
      if (!this.running) {
        return;
      }
      if (this.state == SyncState.Unreachable) {
        TimeSpan wait;
        lock (this.flags) {
          wait = this.retryDelay;
          this.retryDelay = this.retryDelay + this.retryDelay > LongestRetry ? LongestRetry : this.retryDelay + this.retryDelay;
          this.retryArmed = true;
        }
        AppLog.Information("Sync tries again in {Seconds} s", (int)wait.TotalSeconds);
        Retry.Start(wait, () => {
          lock (this.flags) {
            this.retryArmed = false;
          }
          this.runInBackground(() => Due(true, "retry"));
        });
        return;
      }
      bool armed;
      lock (this.flags) {
        this.retryDelay = FirstRetry;
        armed = this.retryArmed;
        this.retryArmed = false;
      }
      if (armed) {
        Retry.Stop();
      }
    }

    /// <summary>Sync now (Settings): a round in the background.</summary>
    public void SyncNow() {
      if (IsOn) {
        StartRound(true, "Sync now");
      }
    }

    /// <summary>
    /// When MDSHO closes: sends the changes made since the last round that reached the sync place, or tries to when that
    /// isn't known. It waits at most <see cref="WaitLimit"/>, also for a round already running; past that it gives up and
    /// the changes go at the next start. With nothing to send it doesn't sync, and a running round is stopped, not waited
    /// for. No other round starts after this. Never throws.
    /// </summary>
    /// <param name="sending">Called when there may be something to send, before it is sent.</param>
    /// <param name="open">The buttons with unsaved typing; null reads them (which may wait for the window's thread).</param>
    public void RunOnExit(Action sending = null, ISet<long> open = null) {
      this.exiting = true;
      try {
        if (!IsOn) {
          return;
        }
        if (!HasUnsent()) {
          AppLog.Information("Sync at exit: nothing to send");
          StopRound();
          return;
        }
        sending?.Invoke();
        // Read before the round, so the round never waits for this thread.
        open ??= OpenWindows();
        if (open == null) {
          StopRound();
          return;
        }
        System.Threading.Tasks.Task round = System.Threading.Tasks.Task.Run(() => Round(open, WaitLimit, ExitWhy));
        if (!round.Wait(WaitLimit)) {
          AppLog.Warning(null, "The sync at exit took longer than {Seconds} s and was skipped; the changes go at the next start", WaitLimit.TotalSeconds);
          StopRound();
        }
      } catch (Exception ex) {
        AppLog.Error(ex, "The sync at exit failed");
      }
    }

    private const string ExitWhy = "exit";

    // True when something here was not sent yet, or that isn't known.
    private bool HasUnsent() {
      try {
        return this.lastStamp == null || SyncEngine.ChangeStamp() != this.lastStamp;
      } catch (Exception ex) {
        AppLog.Warning(ex, "What was not sent yet could not be read");
        return true;
      }
    }

    // MDSHO closes without waiting for the running round, except while it saves the other PCs' changes here (quick).
    private void StopRound() {
      SyncStop stop = this.roundStop;
      if (stop == null) {
        return;
      }
      stop.Ask();
      if (!stop.WaitSaved(WaitLimit)) {
        AppLog.Warning(null, "MDSHO closes while a sync round still saves changes from other PCs");
      }
    }

    // One round. Rounds never overlap. Never throws. The open text windows are read before the lock, so a round waiting
    // on the UI thread never holds it while the UI thread waits for the lock (at exit).
    private void Round(string why) {
      ISet<long> open = OpenWindows();
      if (open != null) {
        Round(open, System.Threading.Timeout.InfiniteTimeSpan, why);
      }
    }

    // The buttons with unsaved typing, or null when they can't be read (the round then waits).
    private ISet<long> OpenWindows() {
      try {
        return this.editing() ?? new HashSet<long>();
      } catch (Exception ex) {
        AppLog.Warning(ex, "The open text windows could not be read; sync waits");
        return null;
      }
    }

    private void Round(ISet<long> open, TimeSpan wait, string why) {
      if (!System.Threading.Monitor.TryEnter(this.gate, wait)) {
        AppLog.Warning(null, "A sync round is still running; this one is skipped");
        return;
      }
      SyncStop stop = new SyncStop();
      this.roundStop = stop;
      // Once MDSHO exits only its own round runs, and not when the round it waited for sent everything. Read after
      // roundStop is set, so exit either finds this round or this round finds the exit.
      if (this.exiting && (why != ExitWhy || !HasUnsent())) {
        this.roundStop = null;
        System.Threading.Monitor.Exit(this.gate);
        return;
      }
      bool wasInRound = inRound;
      inRound = true;
      SyncState before = this.state;
      System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
      SyncResult result = null;
      try {
        try {
          if (!IsOn) {
            return;
          }
          this.state = SyncState.Syncing;
          ResetProgress();
          TellChanged();
          this.kind = SyncSettings.Kind;
          string folder = SyncSettings.Folder;
          ISyncStore store = StoreFor?.Invoke(this.kind, folder);
          // Read before the round, so a PC that writes during it is found by the next check.
          string others = OthersBefore(store);
          result = this.kind != SyncKinds.Folder && store == null ? new SyncResult() : this.run(new SyncOptions {
            Folder = folder,
            Store = store,
            DeviceId = DeviceIdentity.Id,
            DeviceName = DeviceIdentity.Name,
            AppVersion = this.appVersion,
            Editing = open,
            NowMs = () => this.clock.GetUtcNow().ToUnixTimeMilliseconds(),
            FixLink = this.fixLink,
            NewPanelPlace = this.newPanelPlace,
            Progress = OnProgress,
            Stop = stop
          });
          if (result.Stopped) {
            this.state = before;
            AppLog.Information("Sync round ({Why}) stopped: MDSHO is closing", why);
            return;
          }
          if (result.FolderReachable) {
            this.lastStamp = result.SentStamp ?? SyncEngine.ChangeStamp();
            this.othersStamp = others;
          }
          this.peers = result.Peers.ToList();
          this.newerPc = result.NewerPcs.FirstOrDefault();
          this.otherKind = result.OtherKind;
          this.state = !result.FolderReachable ? SyncState.Unreachable : result.OtherKind != null ? SyncState.OtherKind
            : this.newerPc != null ? SyncState.NewerPc : SyncState.UpToDate;
          if (result.Applied) {
            this.applied?.Invoke(result);
          }
          if (result.FolderReachable && this.kind == SyncKinds.Folder) {
            Watch();
          }
        } catch (Exception ex) {
          AppLog.Error(ex, "Sync failed");
          this.state = SyncState.Unreachable;
        }
      } finally {
        ResetProgress();
        inRound = wasInRound;
        this.roundStop = null;
        System.Threading.Monitor.Exit(this.gate);
      }
      LogRound(why, took.ElapsedMilliseconds, result);
      TellChanged();
      AfterRound();
    }

    // One line per round (why, how long, how it ended) and one per status change. Never the data itself.
    private void LogRound(string why, long ms, SyncResult result) {
      SyncState now = this.state;
      AppLog.Information("Sync round ({Why}) took {Ms} ms: {State}; {Applied} changes applied, {Written} files written",
        why, ms, StateWords(now), result?.AppliedCount ?? 0, result?.WrittenCount ?? 0);
      if (this.loggedState != now) {
        if (this.loggedState == null) {
          AppLog.Information("Sync status: {State}", StateWords(now));
        } else {
          AppLog.Information("Sync status: {Old} -> {State}", StateWords(this.loggedState.Value), StateWords(now));
        }
        this.loggedState = now;
      }
    }

    private static string StateWords(SyncState state) {
      switch (state) {
        case SyncState.UpToDate: return "synced";
        case SyncState.Unreachable: return "can't reach the sync place";
        case SyncState.NewerPc: return "another PC has a newer MDSHO";
        case SyncState.OtherKind: return "another kind of sync uses the sync place";
        case SyncState.Off: return "off";
        default: return "syncing";
      }
    }

    // What the other PCs had written, or null when it can't be read (the next check then runs a round).
    private string OthersBefore(ISyncStore store) {
      try {
        return store == null ? null : OthersStampOf?.Invoke(store);
      } catch (Exception ex) {
        AppLog.Information("What the other PCs wrote could not be read before the round: {Reason}", ex.Message);
        return null;
      }
    }

    private void ResetProgress() {
      this.progressDone = 0;
      this.progressTotal = 0;
      this.shownPercent = -1;
    }

    // An item of the round done: tells the app when the percent moved.
    private void OnProgress(int done, int total) {
      if (this.progressDone == 0) {
        this.progressStart = this.clock.GetUtcNow();
        this.progressFirst = done;
      }
      this.progressDone = done;
      this.progressTotal = total;
      int percent = total > 0 ? done * 100 / total : 0;
      if (percent != this.shownPercent) {
        this.shownPercent = percent;
        Changed?.Invoke();
      }
    }
    #endregion RUNNING

    #region TURNING ON AND OFF
    /// <summary>
    /// Apply in Settings with the box ticked: a backup of this PC first, then sync on with this folder and a plain merge
    /// (this PC's data is written, the other PCs' data merged in). No question is asked.
    /// </summary>
    public SyncJoin TurnOn(string folder) => TurnOn(SyncKinds.Folder, folder);

    /// <summary>
    /// Apply with the box ticked: syncs through a folder, Google Drive or OneDrive. A cloud must be connected; a backup is
    /// made first, as for a folder.
    /// </summary>
    public SyncJoin TurnOn(string kind, string folder) {
      if (kind != SyncKinds.Folder) {
        string name = SyncKinds.DisplayName(kind);
        if (!IsSetUp(kind)) {
          return new SyncJoin { Error = name + " is not set up in this version of MDSHO yet." };
        }
        if (!IsConnected(kind)) {
          return new SyncJoin { Error = "Connect to " + name + " first." };
        }
        return Join(kind, SyncSettings.Folder);
      }
      if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) {
        return new SyncJoin { Error = "The sync folder can't be found: " + folder };
      }
      // A folder that hangs (a cloud drive offline) is given up after the time limit.
      System.Threading.Tasks.Task<bool> exists = System.Threading.Tasks.Task.Run(() => FolderExists(folder));
      if (!exists.Wait(WaitLimit)) {
        AppLog.Warning(null, "The sync folder did not answer in {Seconds} s: {Folder}", WaitLimit.TotalSeconds, folder);
        return new SyncJoin { Error = "The sync folder can't be reached: " + folder + ". Is the drive running?" };
      }
      if (!exists.Result) {
        return new SyncJoin { Error = "The sync folder can't be found: " + folder };
      }
      return Join(SyncKinds.Folder, folder);
    }

    // The backup first, then on with the kind and folder, and a round.
    private SyncJoin Join(string kind, string folder) {
      // The backup goes to the backup folder (Settings > Backups), not the sync folder; Back up now writes there the same way.
      string backup = this.backups?.BackUpForSync();
      if (this.backups != null && backup == null) {
        return new SyncJoin { Error = "Sync was not turned on: the backup before it failed. " + (this.backups.LastErrorText ?? "") };
      }
      SyncSettings.Kind = kind;
      SyncSettings.Save(true, folder);
      SyncSettings.BackupNotice = backup;
      AppLog.Information("Sync turned on through {Kind} {Folder}; backup {Backup}", SyncKinds.DisplayName(kind), kind == SyncKinds.Folder ? folder : "", backup);
      this.state = SyncState.Syncing;
      TellChanged();
      // Kept in the sync place too when the user asked (in the background, like every copy there).
      this.backups?.CopyToSyncPlace(backup);
      Watch();
      StartRound(true, "turned on");
      return new SyncJoin { Ok = true, BackupPath = backup };
    }

    /// <summary>Apply with the box cleared: syncing stops. This PC keeps everything; the folder is not touched.</summary>
    public void TurnOff() {
      SyncSettings.Save(false, SyncSettings.Folder);
      this.state = SyncState.Off;
      this.othersStamp = null;
      this.loggedState = null;
      Watch();
      AppLog.Information("Sync turned off");
      TellChanged();
    }

    /// <summary>Once after joining: "A backup ... was made first. Restore... on the Backups page puts it back."; then null.</summary>
    public string TakeBackupNotice() {
      string path = SyncSettings.BackupNotice;
      if (path == null) {
        return null;
      }
      SyncSettings.BackupNotice = null;
      return "A backup of this PC was made before it joined: " + Path.GetFileName(path) + ". Restore... on the Backups page puts it back.";
    }
    #endregion TURNING ON AND OFF

    #region STATUS
    /// <summary>
    /// The status line beside Sync now (and the panels' sync dot): "Sync is off.", "Syncing...", "Syncing 42%, about 1
    /// minute left.", "Shortcuts synced today at 18:41." or "Can't sync. Shortcuts last synced today at 18:40.".
    /// </summary>
    public string StatusText => StatusTextOf(State);

    /// <summary>The status line of a state, with the time as of now (the sync dot keeps a problem's line while sync tries again).</summary>
    public string StatusTextOf(SyncState state) {
      switch (state) {
        case SyncState.Off: return "Sync is off.";
        case SyncState.Syncing:
          TimeSpan? left = TimeLeft;
          return IsBigRound && left != null ? "Syncing " + Percent + "%, " + TimeLeftText(left.Value) + "." : "Syncing...";
        case SyncState.Unreachable:
        case SyncState.OtherKind:
          string last = LastSyncText();
          return last == null ? "Can't sync." : "Can't sync. Shortcuts last synced " + last + ".";
        case SyncState.NewerPc: return "Shortcuts synced " + (LastSyncText() ?? "never") + ", but not with " + this.newerPc + ".";
        default: return "Shortcuts synced " + (LastSyncText() ?? "just now") + ".";
      }
    }

    /// <summary>What went wrong and what to do, for the message space under Sync now (in red); null when all is well.</summary>
    public string StatusHint {
      get {
        switch (State) {
          case SyncState.Unreachable:
            return this.kind == SyncKinds.Folder ? "The sync folder can't be reached: " + this.statusFolder + ". Is the drive running? Your changes are kept and sync later."
              : SyncKinds.DisplayName(this.kind) + " can't be reached: no connection, or this PC is signed out. Your changes are kept and sync later.";
          case SyncState.OtherKind:
            return "This sync " + (this.kind == SyncKinds.Folder ? "folder" : "place") + " is used by a " + SyncKinds.DisplayName(this.otherKind)
              + " sync. Every PC must sync through the same choice.";
          case SyncState.NewerPc: return this.newerPc + " has a newer MDSHO. Update this PC to sync with it.";
          default: return null;
        }
      }
    }

    /// <summary>True when sync is on but something is wrong (the panels show an orange dot).</summary>
    public bool IsProblem => State == SyncState.Unreachable || State == SyncState.OtherKind || State == SyncState.NewerPc;

    /// <summary>True while a round with more than <see cref="BigRound"/> items runs: it shows a percent and a bar.</summary>
    public bool IsBigRound => State == SyncState.Syncing && this.progressTotal > BigRound;

    /// <summary>How far the running round is, 0 to 100.</summary>
    public int Percent => this.progressTotal > 0 ? Math.Min(100, this.progressDone * 100 / this.progressTotal) : 0;

    /// <summary>"84 of 200 items" during a big round, else null.</summary>
    public string ProgressText => IsBigRound ? this.progressDone + " of " + this.progressTotal + " items" : null;

    /// <summary>How long the running round still takes, from its speed so far; null until it has run 2 seconds.</summary>
    public TimeSpan? TimeLeft {
      get {
        int done = this.progressDone - this.progressFirst;
        TimeSpan ran = this.clock.GetUtcNow() - this.progressStart;
        if (done <= 0 || ran < TimeSpan.FromSeconds(2)) {
          return null;
        }
        return TimeSpan.FromSeconds(ran.TotalSeconds * (this.progressTotal - this.progressDone) / done);
      }
    }

    /// <summary>"a few seconds left", "less than a minute left", "about 1 minute left" or "about 3 minutes left".</summary>
    public static string TimeLeftText(TimeSpan left) {
      if (left < TimeSpan.FromSeconds(15)) {
        return "a few seconds left";
      }
      if (left < TimeSpan.FromSeconds(60)) {
        return "less than a minute left";
      }
      int minutes = Math.Max(1, (int)Math.Round(left.TotalMinutes));
      return "about " + minutes + (minutes == 1 ? " minute left" : " minutes left");
    }

    // "just now", "2 minutes ago", "today at 08:41", "yesterday at 08:41" or "on 15 Nov 2026 at 08:41"; null when never.
    private string LastSyncText() {
      if (!this.statusRead) {
        ReadStatus();
      }
      DateTimeOffset? last = this.lastSync;
      if (last == null) {
        return null;
      }
      TimeSpan ago = this.clock.GetUtcNow() - last.Value;
      if (ago < TimeSpan.FromMinutes(1)) {
        return "just now";
      }
      if (ago < TimeSpan.FromHours(1)) {
        int minutes = (int)ago.TotalMinutes;
        return minutes + (minutes == 1 ? " minute ago" : " minutes ago");
      }
      DateTime local = TimeZoneInfo.ConvertTime(last.Value, this.clock.LocalTimeZone).DateTime;
      DateTime today = this.clock.GetLocalNow().Date;
      string clockTime = local.ToString("HH:mm", CultureInfo.InvariantCulture);
      if (local.Date == today) {
        return "today at " + clockTime;
      }
      if (local.Date == today.AddDays(-1)) {
        return "yesterday at " + clockTime;
      }
      return "on " + local.ToString("d MMM yyyy", CultureInfo.InvariantCulture) + " at " + clockTime;
    }

    // A time for the table of other PCs: "Today 08:41", "Yesterday 08:41", "3 days ago" or a date.
    private string When(DateTimeOffset time) {
      DateTime local = TimeZoneInfo.ConvertTime(time, this.clock.LocalTimeZone).DateTime;
      DateTime today = this.clock.GetLocalNow().Date;
      string clockTime = local.ToString("HH:mm", CultureInfo.InvariantCulture);
      if (local.Date == today) {
        return "Today " + clockTime;
      }
      if (local.Date == today.AddDays(-1)) {
        return "Yesterday " + clockTime;
      }
      int days = (today - local.Date).Days;
      if (days > 1 && days < 7) {
        return days + " days ago";
      }
      return local.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>The other PCs: name, last sync and MDSHO version.</summary>
    public IReadOnlyList<SyncPeerRow> PeerRows() {
      return this.peers.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Select(p => new SyncPeerRow {
        Name = p.Name,
        LastSync = p.LastSync == null ? "" : When(p.LastSync.Value),
        Version = p.AppVersion
      }).ToList();
    }
    #endregion STATUS
  }
}
