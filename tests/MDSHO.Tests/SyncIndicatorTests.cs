using System;
using System.Collections.Generic;
using System.IO;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.1.0: the sync dot in every panel's title bar. A hollow circle while sync is off, a steady dot while connected,
  /// a dot that fades in and out while a round runs longer than a second, an orange dot while something is wrong. Its
  /// tooltip says what the Sync page says.
  /// </summary>
  public class SyncIndicatorTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly FakeClock clock = new FakeClock();
    private readonly ScreenSetupTests.FakeTimer dotTimer = new ScreenSetupTests.FakeTimer();
    private readonly string folder;

    public SyncIndicatorTests() {
      folder = Path.Combine(db.Folder, "Sync");
      Directory.CreateDirectory(folder);
    }

    public void Dispose() { db.Dispose(); }

    private SyncService Service(Func<SyncOptions, SyncResult> round) {
      return new SyncService(clock, "2.0.0", new ScreenSetupTests.FakeTimer(), action => action(), null, null, null, null, round);
    }

    private SyncIndicator Indicator(SyncService sync) => new SyncIndicator(sync, dotTimer, action => action());

    [Fact]
    public void Sync_off_shows_the_hollow_dot_and_says_so() {
      SyncService sync = Service(o => new SyncResult { FolderReachable = true });
      SyncIndicator dot = Indicator(sync);
      Assert.Equal(SyncDot.Off, dot.Dot);
      Assert.Equal("Sync is off. Click for Sync settings.", dot.ToolTip);
      Assert.False(dotTimer.Running);
    }

    [Fact]
    public void All_is_well_shows_the_steady_connected_dot() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service(o => new SyncResult { FolderReachable = true });
      SyncIndicator dot = Indicator(sync);
      sync.SyncNow();
      Assert.Equal(SyncDot.Connected, dot.Dot);
      Assert.StartsWith("Shortcuts synced", dot.ToolTip);
      Assert.EndsWith(" Click for Sync settings.", dot.ToolTip);
      Assert.False(dotTimer.Running);
    }

    [Fact]
    public void A_round_shorter_than_a_second_shows_only_the_connected_dot() {
      SyncSettings.Save(true, folder);
      SyncDot during = SyncDot.Problem;
      SyncIndicator dot = null;
      SyncService sync = Service(o => {
        during = dot.Dot;
        Assert.True(dotTimer.Running);
        Assert.Equal(TimeSpan.FromSeconds(1), dotTimer.Delay);
        return new SyncResult { FolderReachable = true };
      });
      dot = Indicator(sync);
      sync.SyncNow();
      Assert.Equal(SyncDot.Connected, during);
      Assert.Equal(SyncDot.Connected, dot.Dot);
      // A late tick after the round changes nothing.
      dotTimer.Fire();
      Assert.Equal(SyncDot.Connected, dot.Dot);
    }

    [Fact]
    public void A_longer_round_shows_the_flashing_dot_with_the_progress_in_its_tooltip() {
      SyncSettings.Save(true, folder);
      List<(SyncDot, string)> seen = new List<(SyncDot, string)>();
      SyncIndicator dot = null;
      SyncService sync = Service(o => {
        dotTimer.Fire();
        seen.Add((dot.Dot, dot.ToolTip));
        o.Progress(1, 200);
        clock.Now = clock.Now.AddSeconds(50);
        o.Progress(84, 200);
        seen.Add((dot.Dot, dot.ToolTip));
        return new SyncResult { FolderReachable = true };
      });
      dot = Indicator(sync);
      List<string> changed = new List<string>();
      dot.PropertyChanged += (s, e) => changed.Add(e.PropertyName);
      sync.SyncNow();
      Assert.Equal(new[] { (SyncDot.Syncing, "Syncing..."), (SyncDot.Syncing, "Syncing 42%, 84 of 200 items, about 1 minute left.") }, seen.ToArray());
      Assert.Equal(SyncDot.Connected, dot.Dot);
      Assert.StartsWith("Shortcuts synced", dot.ToolTip);
      Assert.Contains(nameof(SyncIndicator.Dot), changed);
      Assert.Contains(nameof(SyncIndicator.ToolTip), changed);
    }

    [Fact]
    public void It_follows_the_sync_service_the_app_starts_after_the_panels_opened() {
      SyncSettings.Save(true, folder);
      SyncService early = Service(o => new SyncResult { FolderReachable = false });
      SyncIndicator dot = Indicator(early);
      SyncService started = Service(o => new SyncResult { FolderReachable = false });
      dot.Follow(started);
      // The new service, still idle, leaves the connected dot.
      Assert.Equal(SyncDot.Connected, dot.Dot);
      // The old service no longer moves the dot; the new one does.
      early.SyncNow();
      Assert.Equal(SyncDot.Connected, dot.Dot);
      started.SyncNow();
      Assert.Equal(SyncDot.Problem, dot.Dot);
    }

    [Fact]
    public void The_app_services_move_the_dot_to_a_new_sync_service() {
      using (FakeAppServices services = new FakeAppServices()) {
        SyncIndicator dot = Indicator(services.Services.Sync);
        services.Services.SyncIndicator = dot;
        SyncSettings.Save(true, folder);
        SyncService started = Service(o => new SyncResult { FolderReachable = false });
        services.Services.Sync = started;
        started.SyncNow();
        Assert.Same(dot, services.Services.SyncIndicator);
        Assert.Equal(SyncDot.Problem, dot.Dot);
      }
    }

    [Fact]
    public void A_problem_shows_the_orange_dot_at_once_until_it_is_fixed() {
      SyncSettings.Save(true, folder);
      bool reachable = false;
      SyncIndicator dot = null;
      List<SyncDot> during = new List<SyncDot>();
      SyncService sync = Service(o => {
        during.Add(dot.Dot);
        return new SyncResult { FolderReachable = reachable };
      });
      dot = Indicator(sync);
      sync.SyncNow();
      Assert.Equal(SyncDot.Problem, dot.Dot);
      // The next round keeps it orange while it tries again; no blinking every minute.
      sync.SyncNow();
      Assert.Equal(new[] { SyncDot.Connected, SyncDot.Problem }, during.ToArray());
      Assert.StartsWith("Can't sync. The sync folder can't be reached: ", dot.ToolTip);
      Assert.EndsWith(" Click for Sync settings.", dot.ToolTip);
      reachable = true;
      sync.SyncNow();
      Assert.Equal(SyncDot.Connected, dot.Dot);
      Assert.StartsWith("Shortcuts synced", dot.ToolTip);
    }

    [Fact]
    public void The_tooltip_tells_the_time_of_now_not_of_the_last_change() {
      SyncSettings.Save(true, folder);
      bool reachable = true;
      string during = null;
      SyncIndicator dot = null;
      SyncService sync = Service(o => {
        during = dot.ToolTip;
        return new SyncResult { FolderReachable = reachable };
      });
      dot = Indicator(sync);
      SyncSettings.LastTime = clock.Now;
      sync.SyncNow();
      Assert.Equal("Shortcuts synced just now. Click for Sync settings.", dot.ToolTip);
      clock.Now = clock.Now.AddMinutes(5);
      Assert.Equal("Shortcuts synced 5 minutes ago. Click for Sync settings.", dot.ToolTip);
      reachable = false;
      sync.SyncNow();
      Assert.StartsWith("Can't sync. Shortcuts last synced 5 minutes ago. The sync folder can't be reached: ", dot.ToolTip);
      clock.Now = clock.Now.AddMinutes(5);
      Assert.StartsWith("Can't sync. Shortcuts last synced 10 minutes ago. ", dot.ToolTip);
      // Also while it tries again with the problem's words.
      sync.SyncNow();
      Assert.StartsWith("Can't sync. Shortcuts last synced 10 minutes ago. The sync folder can't be reached: ", during);
    }

    [Fact]
    public void Many_reports_wait_as_one_update_on_the_window_thread() {
      SyncSettings.Save(true, folder);
      Queue<Action> ui = new Queue<Action>();
      int waiting = -1;
      SyncService sync = Service(o => {
        while (ui.Count > 0) { ui.Dequeue()(); }
        for (int i = 1; i <= 100; i++) { o.Progress(i, 100); }
        waiting = ui.Count;
        // An update that ran makes room for the next one.
        ui.Dequeue()();
        o.Progress(50, 100);
        Assert.Single(ui);
        return new SyncResult { FolderReachable = true };
      });
      SyncIndicator dot = new SyncIndicator(sync, dotTimer, ui.Enqueue);
      sync.SyncNow();
      Assert.Equal(1, waiting);
      while (ui.Count > 0) { ui.Dequeue()(); }
      Assert.Equal(SyncDot.Connected, dot.Dot);
      Assert.StartsWith("Shortcuts synced", dot.ToolTip);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_update_reads_nothing_from_the_database(bool reachable) {
      // A read on the window's thread waits while a save or a round uses the database, and typing waits with it.
      SyncSettings.Save(true, folder);
      Queue<Action> ui = new Queue<Action>();
      SyncIndicator dot = null;
      long opened = 0;
      void Drain() {
        long before = ConnectionFactory.OpenCount;
        while (ui.Count > 0) { ui.Dequeue()(); }
        Assert.NotEmpty(dot.ToolTip);
        opened += ConnectionFactory.OpenCount - before;
      }
      SyncService sync = Service(o => {
        Drain();
        dotTimer.Fire();
        o.Progress(30, 100);
        Drain();
        return new SyncResult { FolderReachable = reachable };
      });
      dot = new SyncIndicator(sync, dotTimer, ui.Enqueue);
      sync.SyncNow();
      Drain();
      Assert.Equal(reachable ? SyncDot.Connected : SyncDot.Problem, dot.Dot);
      Assert.Equal(0, opened);
    }

    [Fact]
    public void Turning_sync_off_makes_it_a_hollow_dot_at_once() {
      SyncSettings.Save(true, folder);
      SyncService sync = Service(o => new SyncResult { FolderReachable = true });
      SyncIndicator dot = Indicator(sync);
      sync.SyncNow();
      Assert.Equal(SyncDot.Connected, dot.Dot);
      sync.TurnOff();
      Assert.Equal(SyncDot.Off, dot.Dot);
      Assert.Equal("Sync is off. Click for Sync settings.", dot.ToolTip);
      Assert.False(dotTimer.Running);
    }
  }
}
