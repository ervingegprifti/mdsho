using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.8.1: closing MDSHO doesn't sync when everything here was sent already, doesn't wait for a round that sends nothing,
  /// and never ends in the middle of saving what another PC sent.
  /// </summary>
  public class SyncExitTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly FakeClock clock = new FakeClock();
    private readonly string folder;
    private readonly List<ManualResetEventSlim> holds = new List<ManualResetEventSlim>();
    private readonly List<Task> background = new List<Task>();
    private Func<SyncOptions, SyncResult> run = SyncEngine.Run;
    private int rounds;

    public SyncExitTests() {
      folder = Path.Combine(db.Folder, "Sync");
      Directory.CreateDirectory(folder);
      DeviceIdentity.Name = "Home PC";
      SyncSettings.Save(true, folder);
    }

    public void Dispose() {
      foreach (ManualResetEventSlim hold in holds) {
        hold.Set();
      }
      Task.WaitAll(background.ToArray(), TimeSpan.FromSeconds(10));
      db.Dispose();
    }

    private SyncService Service() {
      return new SyncService(clock, "2.8.1", new ScreenSetupTests.FakeTimer(), action => background.Add(Task.Run(action)), null, () => new HashSet<long>(), null, null,
        options => { Interlocked.Increment(ref rounds); return run(options); });
    }

    // A service whose first round reached the sync place.
    private SyncService Synced() {
      SyncService sync = Service();
      sync.SyncNow();
      Settle();
      Assert.Equal(1, rounds);
      return sync;
    }

    private void Settle() { Task.WaitAll(background.ToArray(), TimeSpan.FromSeconds(10)); }

    private ManualResetEventSlim Hold() {
      ManualResetEventSlim hold = new ManualResetEventSlim();
      holds.Add(hold);
      return hold;
    }

    private static void Change(string title) { DataStore.Panels.UpdateTitle(DataStore.Panels.GetAll()[0].ID, title); }

    private long MySeq => SyncFolder.ReadIndex(new FolderSyncStore(folder), DeviceIdentity.Id).Index?.Seq ?? 0;

    [Fact]
    public void Exit_runs_no_round_when_everything_was_sent() {
      SyncService sync = Synced();
      sync.RunOnExit();
      Assert.Equal(1, rounds);
    }

    [Fact]
    public void Exit_sends_a_change_made_since_the_last_round() {
      SyncService sync = Synced();
      long seq = MySeq;
      Change("Changed");
      sync.RunOnExit();
      Assert.Equal(2, rounds);
      Assert.Equal(seq + 1, MySeq);
    }

    [Fact]
    public void Exit_tries_when_it_is_not_known_whether_something_waits() {
      Service().RunOnExit();
      Assert.Equal(1, rounds);
    }

    [Fact]
    public void Exit_tries_again_when_the_last_round_did_not_reach_the_sync_place() {
      SyncService sync = Synced();
      Change("Changed");
      run = o => new SyncResult();
      sync.SyncNow();
      Settle();
      sync.RunOnExit();
      Assert.Equal(3, rounds);
    }

    [Fact]
    public void A_change_saved_while_a_round_was_sending_still_counts_as_unsent() {
      SyncService sync = Service();
      // Saved after the round read this PC's data and before the round ended.
      run = o => {
        SyncResult r = SyncEngine.Run(o);
        if (rounds == 1) {
          Change("Too late for this round");
        }
        return r;
      };
      sync.SyncNow();
      Settle();
      long seq = MySeq;
      sync.RunOnExit();
      Assert.Equal(2, rounds);
      Assert.Equal(seq + 1, MySeq);
    }

    [Fact]
    public void Exit_does_not_wait_for_a_running_round_that_sends_nothing() {
      SyncService sync = Synced();
      ManualResetEventSlim started = Hold(), release = Hold();
      run = o => { started.Set(); release.Wait(TimeSpan.FromSeconds(20)); return SyncEngine.Run(o); };
      sync.SyncNow();
      Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
      Stopwatch watch = Stopwatch.StartNew();
      sync.RunOnExit();
      Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), "Exit waited " + watch.Elapsed);
      Assert.Equal(2, rounds);
    }

    [Fact]
    public void A_running_round_that_sends_the_change_is_waited_for_and_no_other_runs() {
      SyncService sync = Synced();
      long seq = MySeq;
      Change("Changed");
      ManualResetEventSlim started = Hold();
      run = o => { started.Set(); Thread.Sleep(400); return SyncEngine.Run(o); };
      sync.SyncNow();
      Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
      sync.RunOnExit();
      Assert.Equal(seq + 1, MySeq);
      Assert.Equal(2, rounds);
    }

    [Fact]
    public void A_round_that_goes_on_after_exit_let_it_go_changes_nothing() {
      SyncService sync = Synced();
      string stamp = SyncEngine.ChangeStamp();
      long seq = MySeq;
      // Another PC has a new panel, and this PC's round hangs before it reads it.
      ManualResetEventSlim started = Hold(), release = Hold();
      SyncResult result = null;
      run = o => { started.Set(); release.Wait(TimeSpan.FromSeconds(20)); return result = SyncEngine.Run(o); };
      sync.SyncNow();
      Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
      sync.RunOnExit();
      // MDSHO is closing: a change now (the last places saved) must not be sent half way.
      Change("After");
      release.Set();
      Settle();
      Assert.True(result.Stopped);
      Assert.False(result.Wrote);
      Assert.Equal(seq, MySeq);
      Assert.NotEqual(stamp, SyncEngine.ChangeStamp());
    }

    [Fact]
    public void A_round_starts_no_more_once_MDSHO_exits() {
      SyncService sync = Synced();
      sync.RunOnExit();
      sync.SyncNow();
      Settle();
      Assert.Equal(1, rounds);
    }

    [Fact]
    public void Exit_tells_when_it_sends_and_only_then() {
      SyncService sync = Synced();
      int told = 0;
      sync.RunOnExit(() => told++);
      Assert.Equal(0, told);
      Change("Changed");
      sync.RunOnExit(() => told++);
      Assert.Equal(1, told);
    }

    [Fact]
    public void With_the_open_windows_given_exit_never_asks_the_window_thread() {
      bool asked = false;
      SyncService sync = new SyncService(clock, "2.8.1", new ScreenSetupTests.FakeTimer(), a => a(), null, () => { asked = true; return new HashSet<long>(); }, null, null,
        o => { rounds++; Assert.Contains(7L, o.Editing); return SyncEngine.Run(o); });
      sync.RunOnExit(null, new HashSet<long> { 7 });
      Assert.Equal(1, rounds);
      Assert.False(asked);
    }

    // ---- Stopping a round (SyncStop) ----

    [Fact]
    public void A_stop_is_waited_for_while_a_round_saves_and_a_stopped_round_saves_nothing_more() {
      SyncStop stop = new SyncStop();
      stop.EnterSaving();
      stop.Ask();
      Assert.False(stop.WaitSaved(TimeSpan.FromMilliseconds(50)));
      stop.LeaveSaving();
      Assert.True(stop.WaitSaved(TimeSpan.FromMilliseconds(50)));
      Assert.Throws<SyncStoppedException>(() => stop.EnterSaving());
      Assert.Throws<SyncStoppedException>(() => stop.ThrowIfAsked());
    }

    [Fact]
    public void A_round_stopped_while_it_uploads_keeps_the_index_as_it_was() {
      FakeCloudStore cloud = new FakeCloudStore();
      SyncStop stop = new SyncStop();
      SyncOptions Options(SyncStop s) => new SyncOptions { Store = cloud, DeviceId = DeviceIdentity.Id, DeviceName = "Home PC", AppVersion = "2.8.1", Stop = s };
      Assert.True(SyncEngine.Run(Options(null)).Wrote);
      byte[] index = cloud.Peek(DeviceIdentity.Id + "/" + SyncFolder.IndexName);
      Change("Changed");
      SyncOptions options = Options(stop);
      // The progress comes after each upload: the stop comes after the first one.
      options.Progress = (done, total) => stop.Ask();
      SyncResult result = SyncEngine.Run(options);
      Assert.True(result.Stopped);
      Assert.Same(index, cloud.Peek(DeviceIdentity.Id + "/" + SyncFolder.IndexName));
      // The next round sends it.
      Assert.True(SyncEngine.Run(Options(null)).Wrote);
    }
  }
}
