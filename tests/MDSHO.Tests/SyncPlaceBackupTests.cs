using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Backups kept in the sync place too (this PC's area, a backups subfolder) and the restore points the Restore window
  /// lists: this PC's backup folder and every PC's backups in the sync place.
  /// </summary>
  public class SyncPlaceBackupTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly FakeClock clock = new FakeClock();
    private readonly ScreenSetupTests.FakeTimer timer = new ScreenSetupTests.FakeTimer();
    private readonly string profile;
    private readonly string syncFolder;
    private readonly BackupService backups;
    private readonly SyncService sync;

    public SyncPlaceBackupTests() {
      profile = Path.Combine(db.Folder, "Profile");
      Directory.CreateDirectory(profile);
      syncFolder = Path.Combine(db.Folder, "Sync");
      Directory.CreateDirectory(syncFolder);
      backups = new BackupService(clock, "HOMEPC", profile, "2.1.0", timer, action => action());
      sync = new SyncService(clock, "2.1.0", new ScreenSetupTests.FakeTimer(), action => action(), backups, () => new HashSet<long>(), null);
    }

    public void Dispose() { db.Dispose(); }

    private void SyncOnWithFolder() {
      SyncSettings.Kind = SyncKinds.Folder;
      SyncSettings.Save(true, syncFolder);
    }

    private FakeCloudStore SyncOnWithCloud(string kind = SyncKinds.OneDrive) {
      FakeCloudStore cloud = new FakeCloudStore(kind);
      sync.StoreFor = (k, f) => k == kind ? cloud : null;
      SyncSettings.Kind = kind;
      SyncSettings.Save(true, "");
      return cloud;
    }

    private string MySyncBackups => Path.Combine(syncFolder, DeviceIdentity.Id, BackupService.SyncPlaceFolder);

    private static string[] Files(string folder) {
      return Directory.Exists(folder) ? Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray() : new string[0];
    }

    private static void ChangeData() {
      Panel w = DataStore.Panels.GetAll()[0];
      DataStore.Panels.UpdateTitle(w.ID, "Changed " + Guid.NewGuid().ToString("N"));
    }

    #region SETTING
    [Fact]
    public void Keeping_backups_in_the_sync_place_is_off_by_default_and_saved_at_once() {
      Assert.False(backups.KeepInSyncPlace);
      backups.KeepInSyncPlace = true;
      Assert.Equal("On", DataStore.AppSettings.Get(BackupService.KeepInSyncPlaceKey));
      Assert.True(new BackupService(clock, "HOMEPC", profile, "2.1.0", timer, action => action()).KeepInSyncPlace);
      backups.KeepInSyncPlace = false;
      Assert.False(backups.KeepInSyncPlace);
    }

    [Fact]
    public void The_setting_is_local_to_this_PC() {
      SyncSetting setting = SyncFields.Settings.Single(s => s.Key == BackupService.KeepInSyncPlaceKey);
      Assert.Equal(SyncScope.Local, setting.Scope);
      Assert.Equal(SyncScope.Local, SyncFields.Settings.Single(s => s.Key == BackupService.LastSyncErrorKey).Scope);
    }

    [Fact]
    public void The_sync_service_gives_the_store_only_while_sync_is_on() {
      Assert.Null(sync.CurrentStore());
      SyncOnWithFolder();
      FolderSyncStore store = Assert.IsType<FolderSyncStore>(sync.CurrentStore());
      Assert.Equal(syncFolder, store.Root);
      // A cloud that is not connected has no store.
      SyncSettings.Kind = SyncKinds.OneDrive;
      SyncSettings.Save(true, "");
      Assert.Null(sync.CurrentStore());
    }
    #endregion SETTING

    #region WRITING
    [Fact]
    public void A_daily_backup_is_also_written_to_this_PCs_backups_folder_in_the_sync_place() {
      SyncOnWithFolder();
      backups.KeepInSyncPlace = true;
      Assert.True(backups.RunIfDue());
      string name = Files(backups.Folder).Single();
      Assert.Equal(new[] { name }, Files(MySyncBackups));
      Assert.Equal(File.ReadAllBytes(Path.Combine(backups.Folder, name)), File.ReadAllBytes(Path.Combine(MySyncBackups, name)));
      Assert.Null(backups.LastErrorText);
    }

    [Fact]
    public void Nothing_goes_to_the_sync_place_when_the_setting_is_off() {
      SyncOnWithFolder();
      Assert.True(backups.RunIfDue());
      Assert.Single(Files(backups.Folder));
      Assert.Empty(Files(MySyncBackups));
    }

    [Fact]
    public void Nothing_goes_to_the_sync_place_when_sync_is_off() {
      backups.KeepInSyncPlace = true;
      Assert.True(backups.RunIfDue());
      Assert.Single(Files(backups.Folder));
      Assert.Empty(Directory.GetFileSystemEntries(syncFolder));
      Assert.Null(backups.LastErrorText);
    }

    [Fact]
    public void Back_up_now_is_copied_too() {
      SyncOnWithFolder();
      backups.KeepInSyncPlace = true;
      Assert.True(backups.BackUpNow());
      Assert.Single(Files(MySyncBackups));
    }

    // ---- The copy of the exit backup waits for the next start ----

    // The next start of MDSHO: a new service on the same data.
    private BackupService NextStart(Action<Action> runInBackground = null) {
      BackupService next = new BackupService(clock, "HOMEPC", profile, "2.8.1", timer, runInBackground ?? (action => action())) { SyncStore = sync.CurrentStore };
      next.Start();
      return next;
    }

    [Fact]
    public void A_backup_on_exit_never_touches_the_sync_place_and_shows_no_error() {
      FakeCloudStore cloud = SyncOnWithCloud();
      backups.KeepInSyncPlace = true;
      Assert.True(backups.RunOnExit());
      Assert.Single(Files(backups.Folder));
      Assert.Empty(cloud.Calls);
      Assert.Null(backups.LastErrorText);
    }

    [Fact]
    public void The_next_start_copies_the_exit_backup() {
      SyncOnWithFolder();
      backups.KeepInSyncPlace = true;
      Assert.True(backups.RunOnExit());
      Assert.Null(NextStart().LastErrorText);
      Assert.Equal(Files(backups.Folder), Files(MySyncBackups));
    }

    [Fact]
    public void The_copy_at_start_runs_in_the_background() {
      FakeCloudStore cloud = SyncOnWithCloud();
      backups.KeepInSyncPlace = true;
      Assert.True(backups.RunOnExit());
      List<Action> waiting = new List<Action>();
      NextStart(waiting.Add);
      Assert.Empty(cloud.Calls);
      for (int i = 0; i < waiting.Count; i++) {
        waiting[i]();
      }
      Assert.Contains(cloud.Calls, c => c.StartsWith("write"));
    }

    [Fact]
    public void The_next_start_catches_up_after_a_copy_that_failed_and_clears_its_error() {
      FakeCloudStore cloud = SyncOnWithCloud();
      backups.KeepInSyncPlace = true;
      cloud.Offline = true;
      Assert.True(backups.BackUpNow());
      Assert.NotNull(backups.LastErrorText);
      cloud.Offline = false;
      BackupService next = NextStart();
      string name = Files(backups.Folder).Single();
      Assert.NotNull(cloud.Peek(DeviceIdentity.Id + "/backups/" + name));
      Assert.Null(next.LastErrorText);
    }

    [Fact]
    public void A_copy_that_was_cut_off_is_made_again() {
      FakeCloudStore cloud = SyncOnWithCloud();
      backups.KeepInSyncPlace = true;
      cloud.HalfUploadNext = true;
      Assert.True(backups.BackUpNow());
      NextStart();
      string name = Files(backups.Folder).Single();
      Assert.Equal(File.ReadAllBytes(Path.Combine(backups.Folder, name)), cloud.Peek(DeviceIdentity.Id + "/backups/" + name));
    }

    [Fact]
    public void A_backup_that_is_there_already_is_not_copied_again() {
      FakeCloudStore cloud = SyncOnWithCloud();
      backups.KeepInSyncPlace = true;
      Assert.True(backups.BackUpNow());
      cloud.Calls.Clear();
      NextStart();
      Assert.DoesNotContain(cloud.Calls, c => c.StartsWith("write") || c.StartsWith("delete"));
    }

    [Fact]
    public void Catching_up_keeps_to_the_number_of_backups_to_keep() {
      SyncOnWithFolder();
      backups.KeepInSyncPlace = true;
      backups.Save(true, backups.Folder, 3);
      Directory.CreateDirectory(MySyncBackups);
      for (int day = 1; day <= 3; day++) {
        File.WriteAllText(Path.Combine(MySyncBackups, "MDSHO-backup-HOMEPC-daily-2026-01-0" + day + "-000000.zip"), "x");
      }
      // Older than everything there: it would be deleted at once, so it isn't copied.
      Directory.CreateDirectory(backups.Folder);
      File.WriteAllText(Path.Combine(backups.Folder, "MDSHO-backup-HOMEPC-daily-2025-01-01-000000.zip"), "x");
      // Another PC that shares the backup folder copies its own.
      File.WriteAllText(Path.Combine(backups.Folder, "MDSHO-backup-WORKPC-daily-2026-01-09-000000.zip"), "x");
      Assert.True(backups.RunOnExit());
      NextStart();
      string[] there = Files(MySyncBackups);
      Assert.Equal(3, there.Length);
      Assert.Contains(there, n => n.Contains("-exit-"));
      Assert.DoesNotContain(there, n => n.Contains("2025") || n.Contains("WORKPC") || n.Contains("2026-01-01"));
    }

    [Theory]
    [InlineData("backups off")]
    [InlineData("not kept there")]
    [InlineData("sync off")]
    public void Nothing_is_copied_at_start_when_a_setting_says_no(string why) {
      FakeCloudStore cloud = SyncOnWithCloud();
      backups.KeepInSyncPlace = true;
      Assert.True(backups.RunOnExit());
      if (why == "backups off") {
        backups.Save(false, backups.Folder, 10);
      } else if (why == "not kept there") {
        backups.KeepInSyncPlace = false;
      } else {
        SyncSettings.Save(false, "");
      }
      NextStart();
      Assert.Empty(cloud.Calls);
    }

    [Fact]
    public void Nothing_is_copied_to_a_place_another_kind_of_sync_uses() {
      FakeCloudStore cloud = SyncOnWithCloud(SyncKinds.GoogleDrive);
      cloud.Put(SyncMarker.FileName, System.Text.Encoding.UTF8.GetBytes("{\"kind\": \"OneDrive\"}"));
      backups.KeepInSyncPlace = true;
      Assert.True(backups.RunOnExit());
      NextStart();
      Assert.DoesNotContain(cloud.Calls, c => c.StartsWith("write"));
    }

    [Fact]
    public void A_copy_that_fails_at_start_is_tried_again_an_hour_later() {
      FakeCloudStore cloud = SyncOnWithCloud();
      backups.KeepInSyncPlace = true;
      Assert.True(backups.RunOnExit());
      cloud.Offline = true;
      BackupService next = NextStart();
      Assert.Contains("OneDrive", next.LastErrorText);
      cloud.Offline = false;
      timer.Fire();
      Assert.Null(next.LastErrorText);
      Assert.Contains(cloud.Calls, c => c.StartsWith("write"));
      // All is there now: the next hour asks nothing.
      cloud.Calls.Clear();
      timer.Fire();
      Assert.Empty(cloud.Calls);
    }

    [Fact]
    public void The_backup_before_joining_sync_is_copied_once_sync_is_on() {
      backups.KeepInSyncPlace = true;
      SyncJoin join = sync.TurnOn(syncFolder);
      Assert.True(join.Ok);
      Assert.Equal(new[] { Path.GetFileName(join.BackupPath) }, Files(MySyncBackups));
    }

    [Fact]
    public void The_sync_place_keeps_the_same_number_of_this_PCs_backups_and_never_deletes_others() {
      SyncOnWithFolder();
      backups.KeepInSyncPlace = true;
      backups.Save(true, backups.Folder, 3);
      Directory.CreateDirectory(MySyncBackups);
      // This PC's old backup before sync counts (and goes, as the oldest); another PC's file and other files stay.
      string beforeSync = Path.Combine(MySyncBackups, "MDSHO-backup-HOMEPC-before-sync-2026-01-01-000000.zip");
      string other = Path.Combine(MySyncBackups, "MDSHO-backup-WORKPC-daily-2026-01-01-000000.zip");
      File.WriteAllText(beforeSync, "x");
      string notes = Path.Combine(MySyncBackups, "notes.txt");
      File.WriteAllText(other, "x");
      File.WriteAllText(notes, "x");
      for (int i = 0; i < 5; i++) {
        clock.Now = clock.Now.AddDays(1);
        ChangeData();
        Assert.True(backups.RunIfDue());
      }
      string[] regular = Files(MySyncBackups).Where(n => BackupFiles.IsOf("HOMEPC", n)).ToArray();
      Assert.Equal(3, regular.Length);
      Assert.All(regular, n => Assert.Contains("-daily-", n));
      Assert.Equal(Files(backups.Folder).Where(n => BackupFiles.IsOf("HOMEPC", n)).ToArray(), regular);
      Assert.False(File.Exists(beforeSync));
      Assert.True(File.Exists(other));
      Assert.True(File.Exists(notes));
    }

    [Fact]
    public void A_cloud_sync_place_gets_the_backup_through_its_store() {
      FakeCloudStore cloud = SyncOnWithCloud();
      backups.KeepInSyncPlace = true;
      Assert.True(backups.BackUpNow());
      string name = Files(backups.Folder).Single();
      Assert.Equal(File.ReadAllBytes(Path.Combine(backups.Folder, name)), cloud.Peek(DeviceIdentity.Id + "/backups/" + name));
    }

    [Fact]
    public void A_sync_place_that_fails_keeps_the_local_backup_and_shows_the_error() {
      FakeCloudStore cloud = SyncOnWithCloud();
      cloud.Offline = true;
      backups.KeepInSyncPlace = true;
      using (LogCapture log = new LogCapture()) {
        Assert.True(backups.BackUpNow());
        Assert.Contains(log.Messages, m => m.Contains("OneDrive"));
      }
      Assert.Single(Files(backups.Folder));
      Assert.NotNull(backups.LastBackup);
      Assert.Contains("OneDrive", backups.LastErrorText);
      Assert.Contains("saved on this PC", backups.LastErrorText);
      // The next copy that works clears it.
      cloud.Offline = false;
      Assert.True(backups.BackUpNow());
      Assert.Null(backups.LastErrorText);
    }

    [Fact]
    public void A_sync_place_that_hangs_is_given_up_after_the_time_limit() {
      FakeCloudStore cloud = SyncOnWithCloud();
      cloud.Delay = TimeSpan.FromSeconds(3);
      backups.KeepInSyncPlace = true;
      backups.SyncPlaceReachLimit = TimeSpan.FromMilliseconds(200);
      Stopwatch watch = Stopwatch.StartNew();
      Assert.True(backups.BackUpNow());
      Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), "took " + watch.Elapsed);
      Assert.Single(Files(backups.Folder));
      Assert.Contains("OneDrive", backups.LastErrorText);
    }

    [Fact]
    public void A_local_failure_is_shown_before_a_sync_place_failure() {
      FakeCloudStore cloud = SyncOnWithCloud();
      cloud.Offline = true;
      backups.KeepInSyncPlace = true;
      Assert.True(backups.BackUpNow());
      string blocked = Path.Combine(db.Folder, "file-not-folder");
      File.WriteAllText(blocked, "x");
      Assert.False(backups.BackUpNow(Path.Combine(blocked, "sub")));
      Assert.StartsWith("The last backup failed:", backups.LastErrorText);
      Assert.DoesNotContain("saved on this PC", backups.LastErrorText);
    }
    #endregion WRITING

    #region RESTORE POINTS
    private static string Zip(string folder, string name) {
      Directory.CreateDirectory(folder);
      string path = Path.Combine(folder, name);
      DataExporter.Export(path, new ExportOptions { PcName = "X" });
      return path;
    }

    [Fact]
    public void Restore_points_are_the_backups_on_this_PC_newest_first() {
      Zip(backups.Folder, "MDSHO-backup-HOMEPC-2026-11-10-080000.zip");
      Zip(backups.Folder, "MDSHO-backup-WORK-PC-2026-11-12-080000.zip");
      Zip(backups.Folder, "MDSHO-backup-HOMEPC-before-sync-2026-11-11-080000.zip");
      Zip(backups.Folder, "MDSHO-backup-HOMEPC-before-2.1.0-2026-11-09-080000.zip");
      File.WriteAllText(Path.Combine(backups.Folder, "notes.txt"), "x");
      File.WriteAllText(Path.Combine(backups.Folder, "MDSHO-backup-HOMEPC-2026-11-13-080000.zip.tmp"), "x");
      RestorePointList list = backups.RestorePoints();
      Assert.Null(list.Note);
      Assert.Equal(new[] { "WORK-PC", "HOMEPC", "HOMEPC", "HOMEPC" }, list.Points.Select(p => p.Pc).ToArray());
      Assert.Equal(new[] { 12, 11, 10, 9 }, list.Points.Select(p => p.Time.Day).ToArray());
      Assert.All(list.Points, p => Assert.Equal("This PC", p.Where));
      Assert.Equal("12 Nov 2026 08:00", list.Points[0].WhenText);
      RestorePoint first = list.Points[0];
      Assert.Equal(Path.Combine(backups.Folder, "MDSHO-backup-WORK-PC-2026-11-12-080000.zip"), first.LocalFile(Path.Combine(db.Folder, "Temp")));
    }

    [Fact]
    public void Restore_points_know_the_size_of_the_backup_here_in_a_folder_and_in_the_cloud() {
      SyncOnWithFolder();
      string here = Zip(backups.Folder, "MDSHO-backup-HOMEPC-2026-11-10-080000.zip");
      string there = Zip(Path.Combine(syncFolder, "dev2", "backups"), "MDSHO-backup-WORKPC-2026-11-14-070000.zip");
      List<RestorePoint> points = backups.RestorePoints().Points;
      Assert.Equal(new long?[] { new FileInfo(there).Length, new FileInfo(here).Length }, points.Select(p => p.Size).ToArray());
      FakeCloudStore cloud = SyncOnWithCloud(SyncKinds.GoogleDrive);
      cloud.Put("dev2/backups/MDSHO-backup-LAPTOP-2026-11-15-070000.zip", new byte[3000]);
      RestorePoint inCloud = backups.RestorePoints().Points.Single(p => p.Pc == "LAPTOP");
      Assert.Equal(3000, inCloud.Size);
      Assert.Equal("3 KB", inCloud.SizeText);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData(0L, "0 KB")]
    [InlineData(1L, "1 KB")]
    [InlineData(1024L, "1 KB")]
    [InlineData(1025L, "2 KB")]
    [InlineData(348160L, "340 KB")]
    [InlineData(1048575L, "1.0 MB")]
    [InlineData(1048576L, "1.0 MB")]
    [InlineData(13002342L, "12.4 MB")]
    [InlineData(1073741823L, "1.0 GB")]
    [InlineData(1610612736L, "1.5 GB")]
    public void The_size_reads_in_KB_MB_or_GB(long? bytes, string expected) {
      Assert.Equal(expected, RestorePoint.TextOfSize(bytes));
    }

    [Fact]
    public void No_backup_folder_means_no_restore_points() {
      RestorePointList list = backups.RestorePoints();
      Assert.Empty(list.Points);
      Assert.Null(list.Note);
    }

    [Fact]
    public void With_sync_on_every_PCs_backups_in_the_sync_place_are_listed() {
      SyncOnWithFolder();
      Zip(backups.Folder, "MDSHO-backup-HOMEPC-2026-11-10-080000.zip");
      string otherDevice = Guid.NewGuid().ToString();
      string otherZip = Zip(Path.Combine(syncFolder, otherDevice, "backups"), "MDSHO-backup-WORKPC-2026-11-14-070000.zip");
      Zip(Path.Combine(syncFolder, DeviceIdentity.Id, "backups"), "MDSHO-backup-HOMEPC-2026-11-10-080000.zip");
      // Sync's own files are never restore points.
      Directory.CreateDirectory(Path.Combine(syncFolder, otherDevice, "items"));
      File.WriteAllText(Path.Combine(syncFolder, otherDevice, "items", "abc.json"), "{}");
      RestorePointList list = backups.RestorePoints();
      Assert.Equal(new[] { "WORKPC|Sync folder", "HOMEPC|Sync folder", "HOMEPC|This PC" }.OrderBy(s => s),
        list.Points.Select(p => p.Pc + "|" + p.Where).OrderBy(s => s));
      RestorePoint work = list.Points[0];
      Assert.Equal("WORKPC", work.Pc);
      string temp = Path.Combine(db.Folder, "Temp");
      string copy = work.LocalFile(temp);
      Assert.StartsWith(temp, copy);
      Assert.Equal(File.ReadAllBytes(otherZip), File.ReadAllBytes(copy));
      Assert.Equal(File.ReadAllBytes(otherZip), work.ReadBytes());
    }

    [Fact]
    public void A_cloud_sync_place_lists_under_its_name() {
      FakeCloudStore cloud = SyncOnWithCloud(SyncKinds.GoogleDrive);
      byte[] bytes = File.ReadAllBytes(Zip(Path.Combine(db.Folder, "Out"), "a.zip"));
      cloud.Put("dev2/backups/MDSHO-backup-LAPTOP-2026-11-14-070000.zip", bytes);
      cloud.Put("dev2/index.json", new byte[] { 1 });
      RestorePoint point = backups.RestorePoints().Points.Single();
      Assert.Equal("LAPTOP", point.Pc);
      Assert.Equal("Google Drive", point.Where);
      Assert.Equal(bytes, File.ReadAllBytes(point.LocalFile(Path.Combine(db.Folder, "Temp"))));
    }

    [Fact]
    public void A_sync_place_that_cant_be_reached_still_lists_this_PC_and_says_so() {
      FakeCloudStore cloud = SyncOnWithCloud();
      cloud.Offline = true;
      Zip(backups.Folder, "MDSHO-backup-HOMEPC-2026-11-10-080000.zip");
      RestorePointList list = backups.RestorePoints();
      Assert.Single(list.Points);
      Assert.Contains("OneDrive", list.Note);
    }

    [Fact]
    public void Backup_names_give_the_PC_and_the_time() {
      Assert.True(BackupFiles.TryParse("MDSHO-backup-HOME-PC-2026-11-15-091204.zip", out string pc, out DateTime t));
      Assert.Equal("HOME-PC", pc);
      Assert.Equal(new DateTime(2026, 11, 15, 9, 12, 4), t);
      Assert.True(BackupFiles.TryParse("MDSHO-backup-HOMEPC-before-2.1.0-2026-11-15-091204.zip", out pc, out _));
      Assert.Equal("HOMEPC", pc);
      Assert.True(BackupFiles.TryParse("MDSHO-backup-HOMEPC-before-sync-2026-11-15-091204.zip", out pc, out _));
      Assert.Equal("HOMEPC", pc);
      Assert.False(BackupFiles.TryParse("MDSHO-backup-HOMEPC-2026-11-15-091204.zip.tmp", out _, out _));
      Assert.False(BackupFiles.TryParse("notes.txt", out _, out _));
    }
    #endregion RESTORE POINTS

    #region RESTORE QUESTION
    [Fact]
    public void The_restore_question_names_the_file_and_says_what_happens() {
      ExportManifest m = new ExportManifest { PcName = "HOMEPC", ExportedAtUtc = new DateTime(2026, 11, 15, 9, 12, 0, DateTimeKind.Utc) };
      m.Counts.Windows = 4;
      m.Counts.Clones = 1;
      m.Counts.Shortcuts = 52;
      string text = RestoreQuestion.Text(m, TimeZoneInfo.Utc);
      Assert.StartsWith("Restore the data from HOMEPC, 15 Nov 2026 09:12: 4 panels, 1 clone, 52 buttons?", text);
      Assert.Contains("replaces all panels and buttons on this PC", text);
      Assert.Contains("backup of your current data", text);
      Assert.Contains("restarts", text);
      Assert.DoesNotContain("Add as new", text);
      m.PcName = null;
      Assert.StartsWith("Restore the data from 15 Nov 2026 09:12: 4 panels", RestoreQuestion.Text(m, TimeZoneInfo.Utc));
    }
    #endregion RESTORE QUESTION
  }
}
