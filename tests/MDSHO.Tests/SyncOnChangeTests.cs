using System;
using System.Collections.Generic;
using System.IO;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.3.0: sync runs when something changes, not on timed loops. A saved change syncs about 2 seconds later; a change
  /// in the sync folder from another PC too; Google Drive and OneDrive are checked (cheaply) at start, on wake, on unlock
  /// and on Bring panels to front. Nothing runs while nothing changed; a problem retries with a growing wait.
  /// </summary>
  public class SyncOnChangeTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly FakeClock clock = new FakeClock();
    private readonly ScreenSetupTests.FakeTimer timer = new ScreenSetupTests.FakeTimer();
    // The wait before trying again after a problem: a timer of its own, so it never replaces the wait after a change.
    private readonly ScreenSetupTests.FakeTimer retryTimer = new ScreenSetupTests.FakeTimer();
    private readonly string folder;
    private readonly FakeWatcher watcher = new FakeWatcher();
    private int rounds;
    private SyncService service;

    public SyncOnChangeTests() {
      folder = Path.Combine(db.Folder, "Sync");
      Directory.CreateDirectory(folder);
      DeviceIdentity.Name = "Home PC";
    }

    public void Dispose() {
      service?.Stop();
      db.Dispose();
    }

    // A service that counts the rounds the engine runs.
    private SyncService Service(Func<SyncOptions, SyncResult> run = null) {
      service = new SyncService(clock, "2.3.0", timer, action => action(), null, () => new HashSet<long>(), result => { }, null,
        options => { rounds++; return (run ?? SyncEngine.Run)(options); }) { FolderWatcher = watcher, RetryTimer = retryTimer };
      return service;
    }

    [Fact]
    public void A_save_opens_no_connection_of_its_own() {
      // A running service hears every save; it must not read the database then (a scope's save would open a second
      // connection, and the caller may still be in its transaction).
      Service().Start();
      long id = DataStore.Panels.GetAll()[0].ID;
      long before = ConnectionFactory.OpenCount;
      using (ITransactionScope tx = DataStore.BeginTransaction()) {
        DataStore.Panels.UpdateTitle(id, "Inside");
        tx.Commit();
      }
      DataStore.Panels.UpdateTitle(id, "Outside");
      // One for the scope, one for the save outside it: none for the service.
      Assert.Equal(2, ConnectionFactory.OpenCount - before);
    }

    [Fact]
    public void The_end_of_the_wait_reads_nothing_on_the_window_thread() {
      // The timer ends on the window's thread: a read there waits while the database is in use, and typing with it.
      SyncSettings.Save(true, folder);
      Queue<Action> background = new Queue<Action>();
      service = new SyncService(clock, "2.5.3", timer, background.Enqueue, null, () => new HashSet<long>(), result => { }, null,
        options => { rounds++; return SyncEngine.Run(options); }) { FolderWatcher = watcher, RetryTimer = retryTimer };
      void Work() { while (background.Count > 0) { background.Dequeue()(); } }
      service.Start();
      Work();
      Assert.Equal(1, rounds);
      Change();
      long before = ConnectionFactory.OpenCount;
      timer.Fire();
      Assert.Equal(0, ConnectionFactory.OpenCount - before);
      Work();
      Assert.Equal(2, rounds);
    }

    [Fact]
    public void Clearing_the_save_listeners_leaves_none() {
      // TempDb clears them when a test ends, so a service a test left running hears nothing in the next test.
      int heard = 0;
      DataChanges.Saved += () => heard++;
      DataChanges.ClearListeners();
      Change("After");
      Assert.Equal(0, heard);
    }

    private static void Change(string title = "Changed") {
      DataStore.Panels.UpdateTitle(DataStore.Panels.GetAll()[0].ID, title);
    }

    // The user saving while a round runs (a thread of its own: Task.Wait could run it on the round's thread).
    private static void OnAnotherThread(Action action) {
      System.Threading.Thread thread = new System.Threading.Thread(() => action());
      thread.Start();
      thread.Join();
    }

    internal sealed class FakeWatcher : ISyncFolderWatcher {
      public string Folder;
      public Action<string> Changed;
      public int Stops;
      public bool IsWatching => Folder != null;
      // Like a FileSystemWatcher: a folder that isn't there can't be watched.
      public void Watch(string folder, Action<string> changed) {
        if (!Directory.Exists(folder)) {
          throw new ArgumentException("The directory name '" + folder + "' does not exist.");
        }
        Folder = folder;
        Changed = changed;
      }
      public void Stop() { Folder = null; Changed = null; Stops++; }
      // Windows stopped telling changes (the folder went away): it says so with the folder itself, then watches nothing.
      public void Lose() {
        Action<string> changed = Changed;
        string lost = Folder;
        Folder = null;
        Changed = null;
        changed(lost);
      }
    }

    // ---- Changes on this PC ----

    [Fact]
    public void A_save_raises_data_changed_once_and_a_transaction_only_when_it_commits() {
      int saved = 0;
      Action count = () => saved++;
      DataChanges.Saved += count;
      try {
        Change("One");
        Assert.Equal(1, saved);
        using (ITransactionScope tx = DataStore.BeginTransaction()) {
          Change("Two");
          Change("Three");
          Assert.Equal(1, saved);
          tx.Commit();
        }
        Assert.Equal(2, saved);
        using (DataStore.BeginTransaction()) {
          Change("Rolled back");
        }
        Assert.Equal(2, saved);
      } finally {
        DataChanges.Saved -= count;
      }
    }

    [Fact]
    public void Nothing_runs_while_nothing_changed() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      Assert.Equal(1, rounds);
      // No loop waits for the next check.
      Assert.False(timer.Running);
      clock.Now = clock.Now.AddHours(1);
      timer.Fire();
      Assert.Equal(1, rounds);
    }

    [Fact]
    public void A_saved_change_syncs_about_two_seconds_later() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      long seq = SyncFolder.ReadIndex(Path.Combine(folder, DeviceIdentity.Id)).Index.Seq;
      Change();
      Assert.True(timer.Running);
      Assert.Equal(SyncService.ChangeWait, timer.Delay);
      Assert.Equal(TimeSpan.FromSeconds(2), SyncService.ChangeWait);
      Assert.Equal(1, rounds);
      timer.Fire();
      Assert.Equal(2, rounds);
      Assert.Equal(seq + 1, SyncFolder.ReadIndex(Path.Combine(folder, DeviceIdentity.Id)).Index.Seq);
    }

    [Fact]
    public void More_changes_in_the_wait_push_the_round_back_and_make_one_round() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      int starts = timer.Starts;
      Change("A");
      Change("B");
      Change("C");
      Assert.Equal(starts + 3, timer.Starts);
      timer.Fire();
      Assert.Equal(2, rounds);
      Assert.False(timer.Running);
    }

    [Fact]
    public void A_save_that_changes_nothing_synced_runs_no_round() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      // A setting this PC keeps for itself is saved: the wait ends with no round.
      DataStore.AppSettings.Set("SomeLocalThing", "x");
      timer.Fire();
      Assert.Equal(1, rounds);
    }

    [Fact]
    public void A_change_in_the_wait_while_a_round_runs_makes_one_more_round_after_it() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service(options => {
        SyncResult result = SyncEngine.Run(options);
        if (rounds == 2) {
          // While the second round runs, the user saves a change (on another thread) and its wait ends.
          OnAnotherThread(() => Change("During the round"));
          timer.Fire();
          Assert.Equal(2, rounds);
        }
        return result;
      });
      sync.Start();
      Change();
      timer.Fire();
      Assert.Equal(3, rounds);
    }

    [Fact]
    public void A_change_saved_during_a_round_is_synced_when_its_wait_ends_after_it() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service(options => {
        SyncResult result = SyncEngine.Run(options);
        if (rounds == 1) {
          OnAnotherThread(() => Change("During the round"));
        }
        return result;
      });
      sync.Start();
      Assert.Equal(1, rounds);
      Assert.True(timer.Running);
      timer.Fire();
      Assert.Equal(2, rounds);
    }

    [Fact]
    public void The_saves_of_a_round_itself_start_nothing() {
      // A round that brings a change from another PC saves it here: that is no reason for another round.
      SyncSettings.Save(true, folder);
      SyncService sync = Service(options => {
        SyncResult result = SyncEngine.Run(options);
        Change("Brought by the round");
        return result;
      });
      sync.Start();
      Assert.False(timer.Running);
    }

    [Fact]
    public void Saves_while_sync_is_off_or_stopped_run_nothing() {
      SyncService sync = Service();
      sync.Start();
      Change("Off");
      Assert.False(timer.Running);
      SyncSettings.Save(true, folder);
      sync.Stop();
      Change("Stopped");
      Assert.False(timer.Running);
      Assert.Equal(0, rounds);
    }

    // ---- Changes from other PCs through a folder ----

    [Fact]
    public void A_folder_sync_watches_the_folder_and_follows_turning_on_and_off() {
      SyncService sync = Service();
      sync.Start();
      Assert.Null(watcher.Folder);
      Assert.True(sync.TurnOn(folder).Ok);
      Assert.Equal(folder, watcher.Folder);
      sync.TurnOff();
      Assert.Null(watcher.Folder);
      Assert.True(sync.TurnOn(folder).Ok);
      sync.Stop();
      Assert.Null(watcher.Folder);
    }

    [Fact]
    public void A_change_from_another_PC_in_the_folder_syncs_after_the_short_wait() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      Assert.Equal(folder, watcher.Folder);
      watcher.Changed(Path.Combine(folder, "other-pc", "index.json"));
      Assert.True(timer.Running);
      Assert.Equal(SyncService.ChangeWait, timer.Delay);
      timer.Fire();
      // Nothing changed here, but the other PC did: a round.
      Assert.Equal(2, rounds);
    }

    [Fact]
    public void The_files_this_PC_writes_in_the_folder_start_nothing() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      watcher.Changed(Path.Combine(folder, DeviceIdentity.Id, "index.json"));
      watcher.Changed(Path.Combine(folder, DeviceIdentity.Id, "items", "x.json"));
      watcher.Changed(Path.Combine(folder, DeviceIdentity.Id, SyncFolder.PacksName, "x.json"));
      watcher.Changed(Path.Combine(folder, SyncMarker.FileName));
      watcher.Changed(Path.Combine(folder, "other-pc", BackupService.SyncPlaceFolder, "backup.zip"));
      Assert.False(timer.Running);
      Assert.Equal(1, rounds);
    }

    [Fact]
    public void A_cloud_sync_does_not_watch_a_folder() {
      SyncSettings.Kind = SyncKinds.OneDrive;
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.StoreFor = (kind, f) => null;
      sync.Start();
      Assert.Null(watcher.Folder);
    }

    // ---- Changes from other PCs through Google Drive or OneDrive ----

    [Fact]
    public void The_check_runs_a_round_only_when_the_other_PCs_changed() {
      SyncSettings.Save(true, folder);
      string stamp = "A";
      int checks = 0;
      SyncService sync = Service();
      sync.OthersStampOf = store => { checks++; return stamp; };
      sync.Start();
      Assert.Equal(1, rounds);
      // Nothing new in the sync place: no round.
      sync.CheckForChanges();
      Assert.Equal(1, rounds);
      Assert.True(checks >= 2);
      // Another PC wrote: a round.
      stamp = "B";
      sync.CheckForChanges();
      Assert.Equal(2, rounds);
      sync.CheckForChanges();
      Assert.Equal(2, rounds);
    }

    [Fact]
    public void The_check_does_nothing_while_sync_is_off_and_a_failed_check_is_quiet() {
      SyncService sync = Service();
      int checks = 0;
      sync.OthersStampOf = store => { checks++; throw new IOException("offline"); };
      sync.Start();
      sync.CheckForChanges();
      Assert.Equal(0, checks);
      SyncSettings.Save(true, folder);
      sync.SyncNow();
      int before = rounds;
      sync.CheckForChanges();
      Assert.Equal(before, rounds);
      Assert.Equal(SyncState.UpToDate, sync.State);
    }

    [Fact]
    public void The_others_stamp_changes_when_another_PC_writes_not_when_this_PC_does() {
      FolderSyncStore store = new FolderSyncStore(folder);
      store.ReplaceIndex("me", new byte[] { 1 });
      store.ReplaceIndex("other", new byte[] { 1 });
      string first = SyncEngine.OthersStamp(store, "me");
      store.ReplaceIndex("me", new byte[] { 2, 2 });
      Assert.Equal(first, SyncEngine.OthersStamp(store, "me"));
      store.ReplaceIndex("other", new byte[] { 3, 3, 3 });
      Assert.NotEqual(first, SyncEngine.OthersStamp(store, "me"));
      string second = SyncEngine.OthersStamp(store, "me");
      // A new PC counts too.
      store.ReplaceIndex("third", new byte[] { 1 });
      Assert.NotEqual(second, SyncEngine.OthersStamp(store, "me"));
    }

    // ---- Problems ----

    [Fact]
    public void A_problem_retries_with_a_growing_wait_and_stops_once_it_works() {
      string gone = Path.Combine(db.Folder, "gone");
      SyncSettings.Save(true, gone);
      SyncService sync = Service();
      sync.Start();
      Assert.Equal(SyncState.Unreachable, sync.State);
      Assert.True(retryTimer.Running);
      Assert.Equal(SyncService.FirstRetry, retryTimer.Delay);
      retryTimer.Fire();
      Assert.Equal(2, rounds);
      Assert.Equal(SyncService.FirstRetry * 2, retryTimer.Delay);
      for (int i = 0; i < 10; i++) {
        retryTimer.Fire();
      }
      Assert.Equal(SyncService.LongestRetry, retryTimer.Delay);
      // The folder is back: the next retry works and no timer is left.
      Directory.CreateDirectory(gone);
      retryTimer.Fire();
      Assert.Equal(SyncState.UpToDate, sync.State);
      Assert.False(retryTimer.Running);
      Assert.False(timer.Running);
    }

    [Fact]
    public void A_retry_never_replaces_the_wait_after_a_change() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      // A change waits its 2 seconds; meanwhile Sync now finds the folder gone and arms a retry.
      Change();
      Directory.Delete(folder, true);
      sync.SyncNow();
      Assert.Equal(SyncState.Unreachable, sync.State);
      Assert.True(retryTimer.Running);
      Assert.True(timer.Running);
      Assert.Equal(SyncService.ChangeWait, timer.Delay);
    }

    [Fact]
    public void A_save_during_a_problem_keeps_the_growing_wait_and_Sync_now_still_runs() {
      string gone = Path.Combine(db.Folder, "gone");
      SyncSettings.Save(true, gone);
      SyncService sync = Service();
      sync.Start();
      retryTimer.Fire();
      Assert.Equal(2, rounds);
      Assert.Equal(SyncService.FirstRetry * 2, retryTimer.Delay);
      // A save waits for the retry already on its way: no round of its own, and the wait doesn't start over.
      Change();
      Assert.False(timer.Running);
      Assert.True(retryTimer.Running);
      Assert.Equal(SyncService.FirstRetry * 2, retryTimer.Delay);
      Assert.Equal(2, rounds);
      // The retry takes the change along once the folder is back.
      Directory.CreateDirectory(gone);
      retryTimer.Fire();
      Assert.Equal(3, rounds);
      Assert.Equal(SyncState.UpToDate, sync.State);
      Assert.NotNull(SyncFolder.ReadIndex(Path.Combine(gone, DeviceIdentity.Id)).Index);
      // Sync now never waits.
      sync.SyncNow();
      Assert.Equal(4, rounds);
    }

    [Fact]
    public void A_save_of_nothing_synced_runs_no_round_while_another_PC_is_newer() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service(options => {
        SyncResult result = SyncEngine.Run(options);
        result.NewerPcs.Add("Work PC");
        return result;
      });
      sync.Start();
      Assert.Equal(SyncState.NewerPc, sync.State);
      DataStore.AppSettings.Set("SomeLocalThing", "x");
      timer.Fire();
      Assert.Equal(1, rounds);
      // A synced change still goes.
      Change();
      timer.Fire();
      Assert.Equal(2, rounds);
    }

    [Fact]
    public void A_check_while_a_round_runs_makes_one_more_round_after_it() {
      SyncSettings.Save(true, folder);
      string stamp = "A";
      SyncService sync = Service(options => {
        SyncResult result = SyncEngine.Run(options);
        if (rounds == 2) {
          // Another PC wrote while this round runs, and the PC wakes up: the check must not be lost.
          stamp = "B";
          service.CheckForChanges();
          Assert.Equal(2, rounds);
        }
        return result;
      });
      sync.OthersStampOf = store => stamp;
      sync.Start();
      sync.SyncNow();
      Assert.Equal(3, rounds);
      Assert.False(timer.Running);
    }

    [Fact]
    public void Renaming_this_PC_syncs_the_new_name() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      DeviceIdentity.Name = "Work PC";
      Assert.True(timer.Running);
      timer.Fire();
      Assert.Equal(2, rounds);
      Assert.Equal("Work PC", SyncFolder.ReadIndex(Path.Combine(folder, DeviceIdentity.Id)).Index.Name);
    }

    [Fact]
    public void The_other_PCs_unfinished_files_start_nothing() {
      // The engine writes "x.tmp" and renames it; the index is moved to index.prev.json before the new one comes.
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      watcher.Changed(Path.Combine(folder, "other-pc", "index.tmp"));
      watcher.Changed(Path.Combine(folder, "other-pc", SyncFolder.PreviousName));
      watcher.Changed(Path.Combine(folder, "other-pc", "items", "x.json.tmp"));
      watcher.Changed(Path.Combine(folder, "other-pc", SyncFolder.PacksName, "x.json.tmp"));
      Assert.False(timer.Running);
      // A finished pack file still counts: a cloud drive may bring it after the index, and the round that read the
      // index then waits for it.
      watcher.Changed(Path.Combine(folder, "other-pc", SyncFolder.PacksName, "x.json"));
      Assert.True(timer.Running);
    }

    [Fact]
    public void A_folder_that_is_missing_at_start_is_watched_once_it_is_back() {
      string gone = Path.Combine(db.Folder, "gone");
      SyncSettings.Save(true, gone);
      SyncService sync = Service();
      sync.Start();
      Assert.Null(watcher.Folder);
      Directory.CreateDirectory(gone);
      retryTimer.Fire();
      Assert.Equal(SyncState.UpToDate, sync.State);
      Assert.Equal(gone, watcher.Folder);
    }

    [Fact]
    public void A_watcher_that_stopped_runs_a_round_and_watches_again() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      Assert.Equal(folder, watcher.Folder);
      // The folder went away for a moment (a network drive); Windows stopped telling changes.
      watcher.Lose();
      Assert.True(timer.Running);
      timer.Fire();
      Assert.Equal(2, rounds);
      Assert.Equal(folder, watcher.Folder);
      Assert.False(retryTimer.Running);
    }

    [Fact]
    public void A_lost_watcher_with_the_folder_gone_waits_for_the_retry_and_watches_again() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      Directory.Delete(folder, true);
      watcher.Lose();
      timer.Fire();
      Assert.Equal(SyncState.Unreachable, sync.State);
      Assert.Null(watcher.Folder);
      Directory.CreateDirectory(folder);
      retryTimer.Fire();
      Assert.Equal(folder, watcher.Folder);
    }
  }
}
