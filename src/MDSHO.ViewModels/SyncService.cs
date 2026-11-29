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
  /// Keeps this PC in sync with the user's other PCs through a folder. A round runs at start, at the first check (every
  /// 10 seconds) after a local change, every minute to read the other PCs, at exit and on Sync now; each round runs in
  /// the background, never on the UI thread. Turning sync on makes a backup first, then a plain merge. Turning it off
  /// only stops it: this PC keeps everything and the folder is not touched.
  /// </summary>
  public sealed class SyncService {
    /// <summary>How often the check runs.</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(10);
    /// <summary>How often the other PCs are read when nothing changed here.</summary>
    public static readonly TimeSpan ReadEvery = TimeSpan.FromMinutes(1);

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
    private DateTimeOffset? lastRound;
    private string lastStamp;
    private SyncState state = SyncState.Off;
    private List<SyncPeer> peers = new List<SyncPeer>();
    private string newerPc;
    private string kind = SyncKinds.Folder;
    private string otherKind;
    // The running round's progress: files done and in all, and when the first file was done.
    private int progressDone;
    private int progressTotal;
    private DateTimeOffset progressStart;
    private int shownPercent = -1;

    /// <summary>A round with more files than this shows a percent; a smaller one only "Syncing...".</summary>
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

    /// <summary>How often it checks for a local change (<see cref="CheckEvery"/>; the sync lab shortens it).</summary>
    public TimeSpan CheckDelay { get; set; } = CheckEvery;

    /// <summary>How often the other PCs are read with no local change (<see cref="ReadEvery"/>; the sync lab shortens it).</summary>
    public TimeSpan ReadInterval { get; set; } = ReadEvery;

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
        Changed?.Invoke();
        return new SyncConnect { Ok = true, Account = account };
      } catch (CloudSignInException ex) {
        AppLog.Warning(ex, "Signing in to {Kind} did not work", name);
        return new SyncConnect { Error = ex.Message };
      } catch (IOException ex) {
        AppLog.Warning(ex, "Signing in to {Kind} did not work", name);
        return new SyncConnect { Error = "Can't reach " + name + ". Check the connection and try again." };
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
      Changed?.Invoke();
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

    /// <summary>True when sync is on with a folder.</summary>
    public bool IsOn {
      get {
        try {
          return SyncSettings.IsOn;
        } catch (Exception ex) {
          AppLog.Warning(ex, "The sync setting could not be read");
          return false;
        }
      }
    }

    /// <summary>Where sync stands.</summary>
    public SyncState State => !IsOn ? SyncState.Off : this.state == SyncState.Off ? SyncState.Syncing : this.state;

    #region RUNNING
    /// <summary>Syncs now when on, then checks every 10 seconds.</summary>
    public void Start() {
      this.running = true;
      if (IsOn) {
        this.runInBackground(Round);
      }
      Arm();
    }

    /// <summary>Stops the checks.</summary>
    public void Stop() {
      this.running = false;
      this.timer.Stop();
    }

    private void Arm() {
      this.timer.Start(CheckDelay, () => {
        if (!this.running) {
          return;
        }
        try {
          if (IsDue()) {
            this.runInBackground(Round);
          }
        } catch (Exception ex) {
          AppLog.Warning(ex, "The sync check failed");
        }
        Arm();
      });
    }

    // A local change since the last round, or a minute since it.
    private bool IsDue() {
      if (!IsOn) {
        return false;
      }
      if (this.lastRound == null || this.clock.GetUtcNow() - this.lastRound.Value >= ReadInterval) {
        return true;
      }
      return SyncEngine.ChangeStamp() != this.lastStamp;
    }

    /// <summary>Sync now (Settings): a round in the background.</summary>
    public void SyncNow() {
      if (IsOn) {
        this.runInBackground(Round);
      }
    }

    /// <summary>
    /// When MDSHO closes: a last round, waiting at most <see cref="WaitLimit"/>, also for a round already running. Past
    /// that it is skipped and logged; the changes go at the next start. Never throws.
    /// </summary>
    public void RunOnExit() {
      try {
        if (!IsOn) {
          return;
        }
        // Read here (the UI thread at exit), so the round never waits for this thread.
        ISet<long> open = OpenWindows();
        if (open == null) {
          return;
        }
        System.Threading.Tasks.Task round = System.Threading.Tasks.Task.Run(() => Round(open, WaitLimit));
        if (!round.Wait(WaitLimit)) {
          AppLog.Warning(null, "The sync at exit took longer than {Seconds} s and was skipped; the changes go at the next start", WaitLimit.TotalSeconds);
        }
      } catch (Exception ex) {
        AppLog.Error(ex, "The sync at exit failed");
      }
    }

    // One round. Rounds never overlap. Never throws. The open text windows are read before the lock, so a round waiting
    // on the UI thread never holds it while the UI thread waits for the lock (at exit).
    private void Round() {
      ISet<long> open = OpenWindows();
      if (open != null) {
        Round(open, System.Threading.Timeout.InfiniteTimeSpan);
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

    private void Round(ISet<long> open, TimeSpan wait) {
      if (!System.Threading.Monitor.TryEnter(this.gate, wait)) {
        AppLog.Warning(null, "A sync round is still running; this one is skipped");
        return;
      }
      try {
        try {
          if (!IsOn) {
            return;
          }
          this.state = SyncState.Syncing;
          ResetProgress();
          Changed?.Invoke();
          this.kind = SyncSettings.Kind;
          string folder = SyncSettings.Folder;
          ISyncStore store = StoreFor?.Invoke(this.kind, folder);
          SyncResult result = this.kind != SyncKinds.Folder && store == null ? new SyncResult() : this.run(new SyncOptions {
            Folder = folder,
            Store = store,
            DeviceId = DeviceIdentity.Id,
            DeviceName = DeviceIdentity.Name,
            AppVersion = this.appVersion,
            Editing = open,
            NowMs = () => this.clock.GetUtcNow().ToUnixTimeMilliseconds(),
            FixLink = this.fixLink,
            NewPanelPlace = this.newPanelPlace,
            Progress = OnProgress
          });
          this.lastRound = this.clock.GetUtcNow();
          this.lastStamp = SyncEngine.ChangeStamp();
          this.peers = result.Peers.ToList();
          this.newerPc = result.NewerPcs.FirstOrDefault();
          this.otherKind = result.OtherKind;
          this.state = !result.FolderReachable ? SyncState.Unreachable : result.OtherKind != null ? SyncState.OtherKind
            : this.newerPc != null ? SyncState.NewerPc : SyncState.UpToDate;
          if (result.Applied) {
            this.applied?.Invoke(result);
          }
        } catch (Exception ex) {
          AppLog.Error(ex, "Sync failed");
          this.lastRound = this.clock.GetUtcNow();
          this.state = SyncState.Unreachable;
        }
      } finally {
        ResetProgress();
        System.Threading.Monitor.Exit(this.gate);
      }
      Changed?.Invoke();
    }

    private void ResetProgress() {
      this.progressDone = 0;
      this.progressTotal = 0;
      this.shownPercent = -1;
    }

    // A file of the round done: tells the app when the percent moved.
    private void OnProgress(int done, int total) {
      if (this.progressDone == 0) {
        this.progressStart = this.clock.GetUtcNow();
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
      this.lastRound = null;
      this.state = SyncState.Syncing;
      Changed?.Invoke();
      // Kept in the sync place too when the user asked (in the background, like every copy there).
      this.backups?.CopyToSyncPlace(backup);
      this.runInBackground(Round);
      return new SyncJoin { Ok = true, BackupPath = backup };
    }

    /// <summary>Apply with the box cleared: syncing stops. This PC keeps everything; the folder is not touched.</summary>
    public void TurnOff() {
      SyncSettings.Save(false, SyncSettings.Folder);
      this.state = SyncState.Off;
      AppLog.Information("Sync turned off");
      Changed?.Invoke();
    }

    /// <summary>Once after joining: "A backup ... was made first. Settings > Backups > Restore... restores it."; then null.</summary>
    public string TakeBackupNotice() {
      string path = SyncSettings.BackupNotice;
      if (path == null) {
        return null;
      }
      SyncSettings.BackupNotice = null;
      return "A backup of this PC was made before it joined: " + Path.GetFileName(path) + ". Settings > Backups > Restore... restores it.";
    }
    #endregion TURNING ON AND OFF

    #region STATUS
    /// <summary>
    /// The status line beside Sync now (and the panels' sync dot): "Sync is off.", "Syncing...", "Syncing 42%, about 1
    /// minute left.", "Synced today at 18:41." or "Can't sync, last synced today at 18:40.".
    /// </summary>
    public string StatusText {
      get {
        switch (State) {
          case SyncState.Off: return "Sync is off.";
          case SyncState.Syncing:
            TimeSpan? left = TimeLeft;
            return IsBigRound && left != null ? "Syncing " + Percent + "%, " + TimeLeftText(left.Value) + "." : "Syncing...";
          case SyncState.Unreachable:
          case SyncState.OtherKind:
            string last = LastSyncText();
            return last == null ? "Can't sync." : "Can't sync, last synced " + last + ".";
          case SyncState.NewerPc: return "Synced " + (LastSyncText() ?? "never") + ", but not with " + this.newerPc + ".";
          default: return "Synced " + (LastSyncText() ?? "just now") + ".";
        }
      }
    }

    /// <summary>What went wrong and what to do, for the message space under Sync now (in red); null when all is well.</summary>
    public string StatusHint {
      get {
        switch (State) {
          case SyncState.Unreachable:
            return this.kind == SyncKinds.Folder ? "The sync folder can't be reached: " + SyncSettings.Folder + ". Is the drive running? Your changes are kept and sync later."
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

    /// <summary>True while a round with more than <see cref="BigRound"/> files runs: it shows a percent and a bar.</summary>
    public bool IsBigRound => State == SyncState.Syncing && this.progressTotal > BigRound;

    /// <summary>How far the running round is, 0 to 100.</summary>
    public int Percent => this.progressTotal > 0 ? Math.Min(100, this.progressDone * 100 / this.progressTotal) : 0;

    /// <summary>"84 of 200 files" during a big round, else null.</summary>
    public string ProgressText => IsBigRound ? this.progressDone + " of " + this.progressTotal + " files" : null;

    /// <summary>How long the running round still takes, from its speed so far; null until it has run 2 seconds.</summary>
    public TimeSpan? TimeLeft {
      get {
        int done = this.progressDone - 1;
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
      DateTimeOffset? last = SyncSettings.LastTime;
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

    // A time as "today 08:41" (or "Today 08:41" in the table).
    private string When(DateTimeOffset time, bool table) {
      DateTime local = TimeZoneInfo.ConvertTime(time, this.clock.LocalTimeZone).DateTime;
      DateTime today = this.clock.GetLocalNow().Date;
      string clockTime = local.ToString("HH:mm", CultureInfo.InvariantCulture);
      if (local.Date == today) {
        return (table ? "Today " : "today ") + clockTime;
      }
      if (local.Date == today.AddDays(-1)) {
        return (table ? "Yesterday " : "yesterday ") + clockTime;
      }
      int days = (today - local.Date).Days;
      if (table && days > 1 && days < 7) {
        return days + " days ago";
      }
      return local.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>The other PCs: name, last sync and MDSHO version.</summary>
    public IReadOnlyList<SyncPeerRow> PeerRows() {
      return this.peers.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Select(p => new SyncPeerRow {
        Name = p.Name,
        LastSync = p.LastSync == null ? "" : When(p.LastSync.Value, true),
        Version = p.AppVersion
      }).ToList();
    }
    #endregion STATUS
  }
}
