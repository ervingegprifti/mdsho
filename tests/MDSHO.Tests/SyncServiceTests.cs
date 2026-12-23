using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.0.0: sync at start, at exit and on Sync now (the change triggers are in SyncOnChangeTests), turning it on (a
  /// backup first, then a plain merge) and off, and the status Settings shows.
  /// </summary>
  public class SyncServiceTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly FakeClock clock = new FakeClock();
    private readonly ScreenSetupTests.FakeTimer timer = new ScreenSetupTests.FakeTimer();
    private readonly ScreenSetupTests.FakeTimer backupTimer = new ScreenSetupTests.FakeTimer();
    private readonly string folder;
    private readonly string profile;
    private readonly BackupService backups;
    private readonly List<SyncResult> applied = new List<SyncResult>();
    private int backgroundRuns;

    public SyncServiceTests() {
      folder = Path.Combine(db.Folder, "Sync");
      Directory.CreateDirectory(folder);
      profile = Path.Combine(db.Folder, "Profile");
      Directory.CreateDirectory(profile);
      backups = new BackupService(clock, "HOMEPC", profile, "2.0.0", backupTimer, action => action());
      DeviceIdentity.Name = "Home PC";
    }

    public void Dispose() { db.Dispose(); }

    private SyncService Service() {
      return new SyncService(clock, "2.0.0", timer, action => { backgroundRuns++; action(); }, backups,
        () => new HashSet<long>(), result => applied.Add(result));
    }

    private string MyFolder => Path.Combine(folder, DeviceIdentity.Id);
    private long MySeq => SyncFolder.ReadIndex(MyFolder).Index?.Seq ?? 0;

    // Another PC's index with one note, written straight to the folder.
    private string OtherPc(string name, int format = SyncIndex.CurrentFormat) {
      string device = Guid.NewGuid().ToString();
      string other = SyncFolder.DeviceFolder(folder, device);
      SyncIndex index = new SyncIndex { Device = device, Name = name, AppVersion = "2.0.0", Seq = 1, WrittenAt = clock.GetUtcNow().ToUnixTimeMilliseconds() };
      SyncFolder.WriteIndex(other, index);
      if (format != SyncIndex.CurrentFormat) {
        string path = Path.Combine(other, SyncFolder.IndexName);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"format\": " + SyncIndex.CurrentFormat, "\"format\": " + format));
      }
      return device;
    }

    [Fact]
    public void Sync_is_off_until_turned_on() {
      SyncService sync = Service();
      Assert.False(sync.IsOn);
      sync.Start();
      Assert.Equal(SyncState.Off, sync.State);
      Assert.False(Directory.Exists(MyFolder));
    }

    [Fact]
    public void Turning_on_backs_up_first_then_merges_without_asking() {
      SyncService sync = Service();
      SyncJoin join = sync.TurnOn(folder);
      Assert.True(join.Ok);
      Assert.True(File.Exists(join.BackupPath));
      Assert.StartsWith(backups.Folder, join.BackupPath);
      Assert.True(SyncSettings.IsOn);
      Assert.Equal(folder, SyncSettings.Folder);
      Assert.True(MySeq > 0);
      Assert.Equal(SyncState.UpToDate, sync.State);
      // Settings says once that a backup was made and Restore on the Backups page puts it back.
      Assert.Contains("Restore... on the Backups page puts it back", sync.TakeBackupNotice());
      Assert.Null(sync.TakeBackupNotice());
    }

    [Fact]
    public void Turning_on_with_a_folder_that_cannot_be_reached_keeps_sync_off() {
      SyncService sync = Service();
      SyncJoin join = sync.TurnOn(Path.Combine(db.Folder, "no-such-drive"));
      Assert.False(join.Ok);
      Assert.False(SyncSettings.IsOn);
      Assert.False(string.IsNullOrEmpty(join.Error));
    }

    [Fact]
    public void Turning_off_stops_syncing_and_leaves_the_folder_alone() {
      SyncService sync = Service();
      sync.TurnOn(folder);
      long seq = MySeq;
      DateTime written = File.GetLastWriteTimeUtc(Path.Combine(MyFolder, SyncFolder.IndexName));
      sync.TurnOff();
      Assert.False(SyncSettings.IsOn);
      Assert.Equal(SyncState.Off, sync.State);
      DataStore.Panels.UpdateTitle(DataStore.Panels.GetAll()[0].ID, "Changed while off");
      clock.Now = clock.Now.AddMinutes(5);
      timer.Fire();
      sync.RunOnExit();
      Assert.Equal(seq, MySeq);
      Assert.Equal(written, File.GetLastWriteTimeUtc(Path.Combine(MyFolder, SyncFolder.IndexName)));
      Assert.True(Directory.Exists(MyFolder));
    }

    [Fact]
    public void It_syncs_at_start_when_on() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      Assert.True(MySeq > 0);
      Assert.Equal(1, backgroundRuns);
      // No timed check waits after it.
      Assert.False(timer.Running);
    }

    [Fact]
    public void Sync_now_runs_at_once() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.SyncNow();
      Assert.Equal(1, backgroundRuns);
      Assert.True(MySeq > 0);
    }

    [Fact]
    public void Exit_writes_the_last_changes() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      long seq = MySeq;
      DataStore.Panels.UpdateTitle(DataStore.Panels.GetAll()[0].ID, "Changed before exit");
      sync.RunOnExit();
      Assert.Equal(seq + 1, MySeq);
    }

    [Fact]
    public void Exit_gives_up_after_the_time_limit_when_a_round_is_stuck() {
      SyncSettings.Save(true, folder);
      using (System.Threading.ManualResetEventSlim started = new System.Threading.ManualResetEventSlim())
      using (System.Threading.ManualResetEventSlim release = new System.Threading.ManualResetEventSlim()) {
        SyncService sync = new SyncService(clock, "2.0.0", timer, action => System.Threading.Tasks.Task.Run(action), backups,
          () => new HashSet<long>(), result => { }, null, options => {
            started.Set();
            release.Wait(TimeSpan.FromSeconds(30));
            return SyncEngine.Run(options);
          }) { WaitLimit = TimeSpan.FromMilliseconds(300) };
        // A round already running hangs on the folder; exit waits only up to the limit.
        sync.SyncNow();
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        sync.RunOnExit();
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "Exit waited " + watch.Elapsed);
        release.Set();
      }
    }

    [Fact]
    public void Exit_gives_up_after_the_time_limit_when_its_own_round_hangs() {
      SyncSettings.Save(true, folder);
      using (System.Threading.ManualResetEventSlim release = new System.Threading.ManualResetEventSlim()) {
        SyncService sync = new SyncService(clock, "2.0.0", timer, action => action(), backups, () => new HashSet<long>(), result => { }, null,
          options => { release.Wait(TimeSpan.FromSeconds(30)); return SyncEngine.Run(options); }) { WaitLimit = TimeSpan.FromMilliseconds(300) };
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        sync.RunOnExit();
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "Exit waited " + watch.Elapsed);
        release.Set();
      }
      Assert.Equal(TimeSpan.FromSeconds(5), new SyncService(clock, "2.0.0", timer, a => a(), backups, null, null).WaitLimit);
    }

    [Fact]
    public void Turning_on_with_a_folder_that_hangs_gives_up_after_the_time_limit() {
      // Not disposed: the hung check may still be waiting on it when the test ends.
      System.Threading.ManualResetEventSlim release = new System.Threading.ManualResetEventSlim();
      try {
        SyncService sync = Service();
        sync.WaitLimit = TimeSpan.FromMilliseconds(300);
        // Hangs until the test ends (at most 10 seconds), so no check of a hung folder outlives the test.
        sync.FolderExists = path => { release.Wait(TimeSpan.FromSeconds(10)); return true; };
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        SyncJoin join = sync.TurnOn(folder);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "Turning on waited " + watch.Elapsed);
        Assert.False(join.Ok);
        Assert.False(SyncSettings.IsOn);
        Assert.Empty(Directory.Exists(backups.Folder) ? Directory.GetFiles(backups.Folder) : new string[0]);
      } finally {
        release.Set();
      }
    }

    [Fact]
    public void A_folder_that_cannot_be_reached_says_so_and_retries() {
      SyncSettings.Save(true, Path.Combine(db.Folder, "gone"));
      SyncService sync = Service();
      sync.Start();
      Assert.Equal(SyncState.Unreachable, sync.State);
      Assert.Equal("Can't sync.", sync.StatusText);
      Assert.StartsWith("The sync folder can't be reached: ", sync.StatusHint);
      Assert.Contains("Your changes are kept", sync.StatusHint);
      Assert.True(sync.IsProblem);
      Assert.True(timer.Running);
    }

    [Fact]
    public void A_PC_with_a_newer_MDSHO_is_named() {
      OtherPc("Work PC", SyncIndex.CurrentFormat + 1);
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      Assert.Equal(SyncState.NewerPc, sync.State);
      Assert.Equal("Shortcuts synced just now, but not with Work PC.", sync.StatusText);
      Assert.Equal("Work PC has a newer MDSHO. Update this PC to sync with it.", sync.StatusHint);
      Assert.True(sync.IsProblem);
    }

    [Fact]
    public void Up_to_date_says_when_it_last_synced_and_lists_the_other_PCs() {
      OtherPc("Work PC");
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      Assert.Equal("Shortcuts synced just now.", sync.StatusText);
      Assert.Null(sync.StatusHint);
      Assert.False(sync.IsProblem);
      clock.Now = clock.Now.AddMinutes(2);
      Assert.Equal("Shortcuts synced 2 minutes ago.", sync.StatusText);
      clock.Now = clock.Now.AddHours(2);
      Assert.Equal("Shortcuts synced today at 09:12.", sync.StatusText);
      SyncPeerRow row = sync.PeerRows().Single();
      Assert.Equal(("Work PC", "2.0.0"), (row.Name, row.Version));
      Assert.Equal("Today 09:12", row.LastSync);
    }

    // A service whose round only reports progress, as the test says.
    private SyncService Reporting(Action<SyncService, Action<int, int>> round) {
      SyncService sync = null;
      sync = new SyncService(clock, "2.0.0", timer, action => action(), backups, null, null, null, options => {
        round(sync, options.Progress);
        return new SyncResult { FolderReachable = true };
      });
      return sync;
    }

    [Fact]
    public void A_big_round_shows_the_percent_the_files_and_the_time_left() {
      SyncSettings.Save(true, folder);
      List<string> seen = new List<string>();
      SyncService sync = Reporting((s, progress) => {
        progress(1, 200);
        seen.Add(s.StatusText + " | " + s.ProgressText + " | " + s.Percent);
        // No time left until it has run a little.
        clock.Now = clock.Now.AddSeconds(1);
        progress(2, 200);
        seen.Add(s.StatusText);
        clock.Now = clock.Now.AddSeconds(49);
        progress(84, 200);
        seen.Add(s.StatusText + " | " + s.ProgressText + " | " + s.Percent);
        Assert.True(s.IsBigRound);
        Assert.Equal(SyncState.Syncing, s.State);
      });
      sync.SyncNow();
      Assert.Equal(new[] { "Syncing... | 1 of 200 items | 0", "Syncing...", "Syncing 42%, about 1 minute left. | 84 of 200 items | 42" }, seen.ToArray());
      // Done: no progress left over.
      Assert.False(sync.IsBigRound);
      Assert.Null(sync.ProgressText);
      Assert.Equal("Shortcuts synced just now.", sync.StatusText);
    }

    [Fact]
    public void The_time_left_counts_from_the_first_report_also_when_that_was_many_items() {
      SyncSettings.Save(true, folder);
      string status = null;
      SyncService sync = Reporting((s, progress) => {
        progress(100, 400);
        clock.Now = clock.Now.AddSeconds(60);
        // 100 items in a minute, 200 to go.
        progress(200, 400);
        status = s.StatusText;
      });
      sync.SyncNow();
      Assert.Equal("Syncing 50%, about 2 minutes left.", status);
    }

    [Fact]
    public void A_problem_after_a_good_round_says_when_it_last_synced() {
      SyncSettings.Save(true, folder);
      bool reachable = true;
      SyncService sync = new SyncService(clock, "2.0.0", timer, action => action(), backups, null, null, null, options => {
        if (reachable) {
          SyncSettings.LastTime = clock.GetUtcNow();
        }
        return new SyncResult { FolderReachable = reachable };
      });
      sync.SyncNow();
      reachable = false;
      clock.Now = clock.Now.AddHours(1);
      sync.SyncNow();
      Assert.Equal("Can't sync. Shortcuts last synced today at 09:12.", sync.StatusText);
    }

    [Theory]
    [InlineData(5, "a few seconds left")]
    [InlineData(40, "less than a minute left")]
    [InlineData(80, "about 1 minute left")]
    [InlineData(200, "about 3 minutes left")]
    public void The_time_left_is_said_in_plain_words(int seconds, string words) {
      Assert.Equal(words, SyncService.TimeLeftText(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void A_small_round_shows_only_Syncing_and_tells_the_app_when_the_percent_moves() {
      SyncSettings.Save(true, folder);
      int changes = 0;
      string status = null;
      SyncService sync = Reporting((s, progress) => {
        progress(1, 5);
        status = s.StatusText;
        Assert.False(s.IsBigRound);
        Assert.Null(s.ProgressText);
        int before = changes;
        progress(2, 5);
        Assert.True(changes > before);
      });
      sync.Changed += () => changes++;
      sync.SyncNow();
      Assert.Equal("Syncing...", status);
    }

    [Fact]
    public void Changes_from_other_PCs_are_handed_to_the_app() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      // Another PC with a panel of its own.
      string device = Guid.NewGuid().ToString();
      SyncItem panel = new SyncItem { Kind = SyncItem.PanelKind, SyncId = Guid.NewGuid().ToString(), ChangedAt = 5, ChangedBy = device };
      foreach (string column in new[] { "Title", "BorderColor", "BackgroundColor", "TextColor", "TitleBackgroundColor", "TitleTextColor", "Notes", "SortKey" }) {
        panel.Fields[column] = column == "SortKey" ? "a0" : "x";
      }
      panel.Fields["SolidIcons"] = 1L;
      panel.Fields["SingleClickToOpen"] = 0L;
      panel.Fields["ShowVersionInTitle"] = 1L;
      string other = SyncFolder.DeviceFolder(folder, device);
      string hash = SyncFolder.WriteItem(other, panel.ToBytes());
      SyncIndex index = new SyncIndex { Device = device, Name = "Work PC", AppVersion = "2.0.0", Seq = 1 };
      index.Items[panel.SyncId] = new SyncIndexItem { Hash = hash, ChangedAt = 5, ChangedBy = device, Seq = 1 };
      SyncFolder.WriteIndex(other, index);
      sync.SyncNow();
      SyncResult result = applied.Single();
      Assert.Single(result.AddedPanels);
    }
  }
}
