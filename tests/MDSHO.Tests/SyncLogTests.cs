using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The sync lines in the log, for troubleshooting: one per round (why it ran, how long it took, how it ended), one per
  /// status change and when the next try is, the folder watcher starting and stopping, what a cloud check found, and
  /// failed cloud calls (method, API and status: no addresses, IDs or tokens). Nothing is logged while all is quiet.
  /// </summary>
  public class SyncLogTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly FakeClock clock = new FakeClock();
    private readonly ScreenSetupTests.FakeTimer timer = new ScreenSetupTests.FakeTimer();
    private readonly ScreenSetupTests.FakeTimer retryTimer = new ScreenSetupTests.FakeTimer();
    private readonly SyncOnChangeTests.FakeWatcher watcher = new SyncOnChangeTests.FakeWatcher();
    private readonly string folder;
    private SyncService service;

    public SyncLogTests() {
      folder = Path.Combine(db.Folder, "Sync");
      Directory.CreateDirectory(folder);
      DeviceIdentity.Name = "Home PC";
    }

    public void Dispose() {
      service?.Stop();
      db.Dispose();
    }

    private SyncService Service() {
      service = new SyncService(clock, "2.3.0", timer, action => action(), null, () => new HashSet<long>(), result => { }) {
        FolderWatcher = watcher, RetryTimer = retryTimer
      };
      return service;
    }

    private static void Change(string title = "Secret groceries") {
      DataStore.Panels.UpdateTitle(DataStore.Panels.GetAll()[0].ID, title);
    }

    private static List<string> SyncLines(LogCapture log) => log.Messages.Where(m => m.StartsWith("Sync", StringComparison.Ordinal)).ToList();

    [Fact]
    public void Each_round_says_why_it_ran_how_long_it_took_and_how_it_ended() {
      SyncSettings.Save(true, folder);
      using (LogCapture log = new LogCapture()) {
        SyncService sync = Service();
        sync.Start();
        Change();
        timer.Fire();
        sync.SyncNow();
        List<string> rounds = log.Messages.Where(m => m.StartsWith("Sync round", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, rounds.Count);
        Assert.StartsWith("Sync round (start) took ", rounds[0]);
        Assert.StartsWith("Sync round (save here) took ", rounds[1]);
        Assert.StartsWith("Sync round (Sync now) took ", rounds[2]);
        Assert.Matches(@"took \d+ ms: synced; \d+ changes applied, \d+ files written", rounds[1]);
        // The round after the save wrote this PC's change.
        Assert.DoesNotContain(" 0 files written", rounds[1]);
        // Never the data itself.
        Assert.DoesNotContain("Secret groceries", log.AllText, StringComparison.Ordinal);
      }
    }

    [Fact]
    public void A_status_change_and_the_next_try_are_logged_once() {
      string gone = Path.Combine(db.Folder, "gone");
      SyncSettings.Save(true, gone);
      using (LogCapture log = new LogCapture()) {
        SyncService sync = Service();
        sync.Start();
        Assert.Contains("Sync status: can't reach the sync place", log.Messages);
        Assert.Contains("Sync tries again in 30 s", log.Messages);
        retryTimer.Fire();
        Assert.Contains("Sync tries again in 60 s", log.Messages);
        Assert.Contains(log.Messages, m => m.StartsWith("Sync round (retry) took ", StringComparison.Ordinal) && m.Contains("can't reach the sync place"));
        // Still the same status: said once.
        Assert.Single(log.Messages, m => m.StartsWith("Sync status:", StringComparison.Ordinal));
        Directory.CreateDirectory(gone);
        retryTimer.Fire();
        Assert.Contains("Sync status: can't reach the sync place -> synced", log.Messages);
      }
    }

    [Fact]
    public void Another_PC_with_a_newer_MDSHO_is_a_status_change() {
      SyncSettings.Save(true, folder);
      using (LogCapture log = new LogCapture()) {
        service = new SyncService(clock, "2.3.0", timer, action => action(), null, () => new HashSet<long>(), result => { }, null, options => {
          SyncResult result = SyncEngine.Run(options);
          result.NewerPcs.Add("Work PC");
          return result;
        }) { FolderWatcher = watcher, RetryTimer = retryTimer };
        service.Start();
        Assert.Contains("Sync status: another PC has a newer MDSHO", log.Messages);
      }
    }

    [Fact]
    public void The_folder_watcher_starting_and_stopping_is_logged() {
      using (LogCapture log = new LogCapture()) {
        SyncService sync = Service();
        sync.Start();
        Assert.True(sync.TurnOn(folder).Ok);
        Assert.Contains("Sync watches the folder " + folder, log.Messages);
        sync.TurnOff();
        Assert.Contains("Sync no longer watches the folder", log.Messages);
      }
    }

    [Fact]
    public void A_check_says_nothing_new_or_changes_found_and_why_it_ran() {
      SyncSettings.Save(true, folder);
      string stamp = "A";
      SyncService sync = Service();
      sync.OthersStampOf = store => stamp;
      sync.Start();
      using (LogCapture log = new LogCapture()) {
        sync.CheckForChanges("wake");
        Assert.Equal(new[] { "Sync check (wake): nothing new" }, SyncLines(log));
        stamp = "B";
        sync.CheckForChanges("unlock");
        Assert.Contains("Sync check (unlock): changes found", log.Messages);
        Assert.Contains(log.Messages, m => m.StartsWith("Sync round (check at unlock) took ", StringComparison.Ordinal));
      }
    }

    [Fact]
    public void Nothing_is_logged_while_nothing_synced_changed() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service();
      sync.Start();
      using (LogCapture log = new LogCapture()) {
        DataStore.AppSettings.Set("SomeLocalThing", "x");
        timer.Fire();
        Assert.Empty(log.Messages);
      }
    }

    [Fact]
    public void A_failed_cloud_call_says_the_method_the_API_and_the_status_only() {
      FakeHttp http = new FakeHttp(r => FakeHttp.Status(HttpStatusCode.Forbidden));
      CloudHttp cloud = new CloudHttp(SyncKinds.OneDrive, http, ct => Task.FromResult("secret-token"), () => { });
      using (LogCapture log = new LogCapture()) {
        Assert.Throws<SyncStoreException>(() => new OneDriveStore(cloud).Read("pc-id-123", "index.json"));
        Assert.Contains("OneDrive: GET to Graph answered 403", log.Messages);
        Assert.DoesNotContain("secret-token", log.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain("pc-id-123", log.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain("graph.microsoft.com", log.AllText, StringComparison.Ordinal);
      }
      FakeHttp drive = new FakeHttp(r => FakeHttp.Status(HttpStatusCode.Forbidden));
      CloudHttp driveHttp = new CloudHttp(SyncKinds.GoogleDrive, drive, ct => Task.FromResult("secret-token"), () => { });
      using (LogCapture log = new LogCapture()) {
        Assert.Throws<SyncStoreException>(() => new GoogleDriveStore(driveHttp).Devices());
        Assert.Contains("Google Drive: GET to Drive answered 403", log.Messages);
        Assert.DoesNotContain("googleapis.com", log.AllText, StringComparison.Ordinal);
      }
    }
  }
}
