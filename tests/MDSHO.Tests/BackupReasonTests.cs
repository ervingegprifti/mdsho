using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json.Nodes;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Why a backup was made: the tag in its file name, the text the Restore window shows, the backup at each app version
  /// change (with the last version run kept as a local setting), and keeping that counts every backup of this PC.
  /// </summary>
  public class BackupReasonTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly FakeClock clock = new FakeClock();
    private readonly ScreenSetupTests.FakeTimer timer = new ScreenSetupTests.FakeTimer();
    private readonly string profile;
    private static readonly DateTime T = new DateTime(2026, 11, 15, 9, 12, 4);

    public BackupReasonTests() {
      profile = Path.Combine(db.Folder, "Profile");
      Directory.CreateDirectory(profile);
    }

    public void Dispose() { db.Dispose(); }

    private BackupService Service(string version = "2.2.17", string pc = "HOMEPC") {
      return new BackupService(clock, pc, profile, version, timer, action => action());
    }

    private string Folder => Path.Combine(profile, AutoBackupNames.ExpectedFolderName);

    private string[] Files() {
      return Directory.Exists(Folder) ? Directory.GetFiles(Folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray() : new string[0];
    }

    private static void ChangeData() {
      Panel w = DataStore.Panels.GetAll()[0];
      DataStore.Panels.UpdateTitle(w.ID, "Changed " + Guid.NewGuid().ToString("N"));
    }

    private static BackupFileName Parse(string name) {
      Assert.True(BackupFiles.TryParse(name, out BackupFileName parsed), name);
      return parsed;
    }

    #region NAMES AND TEXTS
    [Theory]
    [InlineData(BackupReason.Daily, null, null, "MDSHO-backup-HOMEPC-daily-2026-11-15-091204.zip", "Daily")]
    [InlineData(BackupReason.OnExit, null, null, "MDSHO-backup-HOMEPC-exit-2026-11-15-091204.zip", "On exit")]
    [InlineData(BackupReason.Manual, null, null, "MDSHO-backup-HOMEPC-manual-2026-11-15-091204.zip", "Manual")]
    [InlineData(BackupReason.AppUpdate, "2.2.16", "2.2.17", "MDSHO-backup-HOMEPC-update-2.2.16-2.2.17-2026-11-15-091204.zip", "App update 2.2.16 → 2.2.17")]
    [InlineData(BackupReason.AppUpdate, null, "2.2.16", "MDSHO-backup-HOMEPC-update-to-2.2.16-2026-11-15-091204.zip", "App update to 2.2.16")]
    [InlineData(BackupReason.AppAndDbUpdate, "2.2.16", "2.2.17", "MDSHO-backup-HOMEPC-dbupdate-2.2.16-2.2.17-2026-11-15-091204.zip", "App and DB update 2.2.16 → 2.2.17")]
    [InlineData(BackupReason.AppAndDbUpdate, null, "2.2.16", "MDSHO-backup-HOMEPC-dbupdate-to-2.2.16-2026-11-15-091204.zip", "App and DB update to 2.2.16")]
    [InlineData(BackupReason.BeforeSync, null, null, "MDSHO-backup-HOMEPC-before-sync-2026-11-15-091204.zip", "Before sync")]
    public void Each_reason_has_its_name_and_its_text(BackupReason reason, string from, string to, string name, string text) {
      Assert.Equal(name, BackupFiles.Name("HOMEPC", reason, T, from, to));
      BackupFileName parsed = Parse(name);
      Assert.Equal("HOMEPC", parsed.Pc);
      Assert.Equal(T, parsed.Time);
      Assert.Equal(reason, parsed.Reason);
      Assert.Equal(from, parsed.FromVersion);
      Assert.Equal(to, parsed.ToVersion);
      Assert.Equal(text, parsed.ReasonText);
      // A PC name with dashes still parses whole.
      Assert.Equal("HOME-PC-2", Parse(BackupFiles.Name("HOME-PC-2", reason, T, from, to)).Pc);
    }

    [Theory]
    [InlineData("MDSHO-backup-HOMEPC-2026-11-15-091204.zip", "HOMEPC")]
    [InlineData("MDSHO-backup-HOME-PC-2026-11-15-091204.zip", "HOME-PC")]
    [InlineData("mdsho-backup-homepc-2026-11-15-091204.ZIP", "homepc")]
    public void Old_plain_names_still_parse_and_their_reason_is_not_known(string name, string pc) {
      BackupFileName parsed = Parse(name);
      Assert.Equal(pc, parsed.Pc);
      Assert.Equal(T, parsed.Time);
      Assert.Equal(BackupReason.Unknown, parsed.Reason);
      Assert.Equal("—", parsed.ReasonText);
      Assert.True(BackupFiles.TryParse(name, out string oldPc, out DateTime oldTime));
      Assert.Equal(pc, oldPc);
      Assert.Equal(T, oldTime);
    }

    // Old before-<version> names were always made before a database upgrade, to that version.
    [Theory]
    [InlineData("MDSHO-backup-HOMEPC-before-1.12.0-2026-11-15-091204.zip", "HOMEPC", "1.12.0")]
    [InlineData("MDSHO-backup-HOME-PC-before-2.2.15-2026-11-15-091204.zip", "HOME-PC", "2.2.15")]
    public void Old_names_before_a_version_were_an_app_and_DB_update(string name, string pc, string version) {
      BackupFileName parsed = Parse(name);
      Assert.Equal(pc, parsed.Pc);
      Assert.Equal(T, parsed.Time);
      Assert.Equal(BackupReason.AppAndDbUpdate, parsed.Reason);
      Assert.Null(parsed.FromVersion);
      Assert.Equal(version, parsed.ToVersion);
      Assert.Equal("App and DB update to " + version, parsed.ReasonText);
      Assert.True(BackupFiles.IsOf(pc, name));
    }

    [Fact]
    public void Other_files_are_not_backups() {
      foreach (string name in new[] { "notes.txt", "MDSHO-backup-HOMEPC-daily-2026-11-15-091204.zip.tmp", "MDSHO-backup-HOMEPC-2026-11-15-0912.zip",
          "MDSHO-before-import-20261115-091204.zip", "MDSHO-export-HOMEPC-2026-11-15-0912.zip" }) {
        Assert.False(BackupFiles.TryParse(name, out BackupFileName _), name);
      }
    }

    [Fact]
    public void A_backup_of_this_PC_is_any_reason_and_old_names_but_not_another_PC() {
      foreach (BackupReason reason in Enum.GetValues<BackupReason>().Where(r => r != BackupReason.Unknown)) {
        Assert.True(BackupFiles.IsOf("HOMEPC", BackupFiles.Name("HOMEPC", reason, T, "2.2.16", "2.2.17")), reason.ToString());
        Assert.False(BackupFiles.IsOf("HOME", BackupFiles.Name("HOMEPC", reason, T, "2.2.16", "2.2.17")), reason.ToString());
      }
      Assert.True(BackupFiles.IsOf("HOMEPC", "MDSHO-backup-HOMEPC-2026-11-15-091204.zip"));
      Assert.True(BackupFiles.IsOf("HOMEPC", "MDSHO-backup-HOMEPC-before-1.12.0-2026-11-15-091204.zip"));
      Assert.False(BackupFiles.IsOf("HOME", "MDSHO-backup-HOME-PC-2026-11-15-091204.zip"));
      Assert.False(BackupFiles.IsOf("HOMEPC", "MDSHO-before-import-20261115-091204.zip"));
    }

    // What an MDSHO from before this change (2.2.15) makes of the new names: its TryParse and IsRegularOf, copied here.
    [Fact]
    public void An_older_MDSHO_lists_the_new_names_with_the_tag_in_the_PC_and_never_deletes_them() {
      System.Text.RegularExpressions.Regex oldAny = new System.Text.RegularExpressions.Regex(
        @"^MDSHO-backup-(?<pc>.+?)-(?:before-.+?-)?(?<time>\d{4}-\d{2}-\d{2}-\d{6})\.zip$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
      bool OldIsRegularOf(string pc, string name) => System.Text.RegularExpressions.Regex.IsMatch(name,
        "^MDSHO-backup-" + System.Text.RegularExpressions.Regex.Escape(pc) + @"-\d{4}-\d{2}-\d{2}-\d{6}\.zip$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
      Dictionary<BackupReason, string> oldPc = new Dictionary<BackupReason, string> {
        [BackupReason.Daily] = "HOMEPC-daily",
        [BackupReason.OnExit] = "HOMEPC-exit",
        [BackupReason.Manual] = "HOMEPC-manual",
        [BackupReason.AppUpdate] = "HOMEPC-update-2.2.16-2.2.17",
        [BackupReason.AppAndDbUpdate] = "HOMEPC-dbupdate-2.2.16-2.2.17",
        [BackupReason.BeforeSync] = "HOMEPC",
      };
      foreach (KeyValuePair<BackupReason, string> entry in oldPc) {
        string name = BackupFiles.Name("HOMEPC", entry.Key, T, "2.2.16", "2.2.17");
        System.Text.RegularExpressions.Match match = oldAny.Match(name);
        Assert.True(match.Success, name);
        Assert.Equal(entry.Value, match.Groups["pc"].Value);
        Assert.Equal("2026-11-15-091204", match.Groups["time"].Value);
        Assert.False(OldIsRegularOf("HOMEPC", name), name);
      }
    }
    #endregion NAMES AND TEXTS

    #region WHICH REASON EACH BACKUP HAS
    [Fact]
    public void The_daily_backup_on_exit_and_back_up_now_are_tagged() {
      BackupService s = Service();
      Assert.True(s.RunIfDue());
      ChangeData();
      clock.Now = clock.Now.AddMinutes(1);
      Assert.True(s.RunOnExit());
      clock.Now = clock.Now.AddMinutes(1);
      Assert.True(s.BackUpNow());
      Assert.Equal(new[] {
        "MDSHO-backup-HOMEPC-daily-2026-11-15-091204.zip",
        "MDSHO-backup-HOMEPC-exit-2026-11-15-091304.zip",
        "MDSHO-backup-HOMEPC-manual-2026-11-15-091404.zip",
      }, Files());
    }

    [Fact]
    public void The_backup_before_joining_sync_is_tagged() {
      string path = Service().BackUpForSync();
      Assert.Equal("MDSHO-backup-HOMEPC-before-sync-2026-11-15-091204.zip", Path.GetFileName(path));
    }

    [Fact]
    public void Restore_points_carry_the_reason_text() {
      BackupService s = Service();
      Directory.CreateDirectory(Folder);
      foreach (string name in new[] { "MDSHO-backup-HOMEPC-update-2.2.16-2.2.17-2026-11-10-080000.zip", "MDSHO-backup-HOMEPC-2026-11-09-080000.zip" }) {
        DataExporter.Export(Path.Combine(Folder, name), new ExportOptions { PcName = "HOMEPC" });
      }
      List<RestorePoint> points = s.RestorePoints().Points;
      Assert.Equal(new[] { "App update 2.2.16 → 2.2.17", "—" }, points.Select(p => p.Reason).ToArray());
    }
    #endregion WHICH REASON EACH BACKUP HAS

    #region APP VERSION CHANGE
    [Fact]
    public void The_last_version_run_is_a_local_setting() {
      Assert.Equal("LastAppVersion", BackupService.LastAppVersionKey);
      Assert.Equal(SyncScope.Local, SyncFields.Settings.Single(x => x.Key == BackupService.LastAppVersionKey).Scope);
      BackupService s = Service("2.2.17");
      Assert.Null(s.LastAppVersion);
      s.RememberAppVersion();
      Assert.Equal("2.2.17", DataStore.AppSettings.Get(BackupService.LastAppVersionKey));
      Assert.Equal("2.2.17", Service("2.2.18").LastAppVersion);
    }

    [Fact]
    public void An_app_update_without_a_database_change_is_backed_up_once() {
      Service("2.2.16").RememberAppVersion();
      Service().Save(false, Folder, 10); // whatever the on/off setting
      BackupService s = Service("2.2.17");
      string path = s.BackUpOnVersionChange();
      Assert.Equal(Path.Combine(Folder, "MDSHO-backup-HOMEPC-update-2.2.16-2.2.17-2026-11-15-091204.zip"), path);
      Assert.True(File.Exists(path));
      Assert.Equal("HOMEPC", (string)Manifest(path)["pcName"]);
      s.RememberAppVersion();
      // The next start of the same version makes none.
      clock.Now = clock.Now.AddMinutes(1);
      Assert.Null(Service("2.2.17").BackUpOnVersionChange());
      Assert.Single(Files());
    }

    [Fact]
    public void An_app_update_from_a_version_not_known_says_to() {
      string path = Service("2.2.16").BackUpOnVersionChange();
      Assert.Equal("MDSHO-backup-HOMEPC-update-to-2.2.16-2026-11-15-091204.zip", Path.GetFileName(path));
    }

    [Fact]
    public void A_fresh_install_without_data_makes_no_update_backup() {
      using (TempDb fresh = new TempDb(false)) {
        Assert.Null(Service("2.2.16").BackUpOnVersionChange());
        Assert.False(File.Exists(fresh.DbPath));
        Assert.Empty(Files());
      }
    }

    [Fact]
    public void A_database_from_a_newer_MDSHO_makes_no_backup() {
      Service("2.2.18").RememberAppVersion();
      Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
      db.Exec("PRAGMA user_version = " + (AppConstants.DatabaseVersion + 1) + ";");
      Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
      Assert.Null(Service("2.2.17").BackUpOnVersionChange());
      Assert.Empty(Files());
    }

    [Fact]
    public void An_update_that_upgrades_the_database_backs_up_the_old_data_with_both_versions() {
      Service("2.2.16").RememberAppVersion();
      MakeOlderDatabase();
      string path = Service("2.2.17").BackUpOnVersionChange();
      Assert.Equal(Path.Combine(Folder, "MDSHO-backup-HOMEPC-dbupdate-2.2.16-2.2.17-2026-11-15-091204.zip"), path);
      Assert.Equal(9, (int)Manifest(path)["schemaVersion"]);
      Assert.Equal(9, db.Scalar("PRAGMA user_version")); // nothing upgraded yet
      DataStore.Upgrade();
      Service("2.2.17").RememberAppVersion();
      Assert.Equal("2.2.17", Service("2.2.17").LastAppVersion);
    }

    [Fact]
    public void A_database_upgrade_from_a_version_not_known_says_to() {
      MakeOlderDatabase();
      string path = Service("2.2.17").BackUpOnVersionChange();
      Assert.Equal("MDSHO-backup-HOMEPC-dbupdate-to-2.2.17-2026-11-15-091204.zip", Path.GetFileName(path));
    }

    [Fact]
    public void The_app_backs_up_before_the_upgrade_and_remembers_the_version_after_it() {
      string source = File.ReadAllText(Path.Combine(ThirdPartyNoticesTests.RepoRoot(), "src", "MDSHO.App", "App.xaml.cs")).Replace("\r\n", "\n");
      int begin = source.IndexOf("    private bool DatabaseUpdate() {", StringComparison.Ordinal);
      Assert.True(begin >= 0);
      int end = source.IndexOf("\n    }", begin, StringComparison.Ordinal);
      int backup = source.IndexOf("Backups.BackUpOnVersionChange();", begin, StringComparison.Ordinal);
      int upgrade = source.IndexOf(".Upgrade();", begin, StringComparison.Ordinal);
      int remember = source.IndexOf("RememberVersion(AppServices.Current.Backups, AppServices.Current.WhatsNew);", begin, StringComparison.Ordinal);
      Assert.True(begin < backup && backup < upgrade && upgrade < remember && remember < end);
      // What's new reads the old version before this one is saved over it.
      int helper = source.IndexOf("void RememberVersion(", StringComparison.Ordinal);
      int read = source.IndexOf("whatsNew.RecordUpdate(backups.LastAppVersion);", helper, StringComparison.Ordinal);
      int save = source.IndexOf("backups.RememberAppVersion();", helper, StringComparison.Ordinal);
      Assert.True(helper >= 0 && helper < read && read < save);
      Assert.DoesNotContain("BackUpBeforeUpgrade", source);
    }

    // A database from an older MDSHO: version 9, before the note colour columns.
    private void MakeOlderDatabase() {
      Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
      db.DropSyncTriggers();
      db.Exec("ALTER TABLE Shortcuts DROP COLUMN NoteTextColor; PRAGMA user_version = 9;");
      Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    private static JsonNode Manifest(string zip) {
      using (ZipArchive archive = ZipFile.OpenRead(zip))
      using (StreamReader reader = new StreamReader(archive.GetEntry("manifest.json").Open())) {
        return JsonNode.Parse(reader.ReadToEnd());
      }
    }
    #endregion APP VERSION CHANGE

    #region KEEPING
    [Fact]
    public void Keeping_counts_every_backup_of_this_PC_oldest_first_and_leaves_other_files() {
      Directory.CreateDirectory(Folder);
      // Oldest first, of every reason and old names; names don't sort by time, so the time in them decides.
      string[] mine = {
        "MDSHO-backup-HOMEPC-update-2.2.15-2.2.16-2026-10-01-080000.zip",
        "MDSHO-backup-HOMEPC-2026-10-02-080000.zip",
        "MDSHO-backup-HOMEPC-before-1.12.0-2026-10-03-080000.zip",
        "MDSHO-backup-HOMEPC-before-sync-2026-10-04-080000.zip",
        "MDSHO-backup-HOMEPC-dbupdate-to-2.2.16-2026-10-05-080000.zip",
        "MDSHO-backup-HOMEPC-exit-2026-10-06-080000.zip",
        "MDSHO-backup-HOMEPC-daily-2026-10-07-080000.zip",
      };
      string[] others = {
        "MDSHO-backup-WORKPC-daily-2026-01-01-080000.zip",
        "MDSHO-backup-WORKPC-2026-01-01-080000.zip",
        "MDSHO-backup-HOME-PC-2026-01-01-080000.zip",
        "MDSHO-backup-HOMEPC-daily-2026-01-01-080000.zip.tmp",
        "MDSHO-before-import-20260101-080000.zip",
        "notes.txt",
      };
      foreach (string name in mine.Concat(others)) {
        File.WriteAllText(Path.Combine(Folder, name), "x");
      }
      BackupService s = Service();
      s.Save(true, Folder, 3);
      Assert.True(s.BackUpNow());
      string[] left = Files();
      Assert.All(others, name => Assert.Contains(name, left));
      Assert.Equal(new[] { mine[5], mine[6], "MDSHO-backup-HOMEPC-manual-2026-11-15-091204.zip" }.OrderBy(n => n, StringComparer.Ordinal),
        left.Where(n => BackupFiles.IsOf("HOMEPC", n)));
    }

    [Fact]
    public void An_update_backup_and_a_backup_before_sync_also_keep_to_the_count() {
      Directory.CreateDirectory(Folder);
      for (int i = 1; i <= 3; i++) {
        File.WriteAllText(Path.Combine(Folder, "MDSHO-backup-HOMEPC-daily-2026-10-0" + i + "-080000.zip"), "x");
      }
      Service().Save(true, Folder, 3);
      Service("2.2.17").BackUpOnVersionChange();
      Assert.Equal(new[] { "MDSHO-backup-HOMEPC-daily-2026-10-02-080000.zip", "MDSHO-backup-HOMEPC-daily-2026-10-03-080000.zip",
        "MDSHO-backup-HOMEPC-update-to-2.2.17-2026-11-15-091204.zip" }, Files());
      clock.Now = clock.Now.AddMinutes(1);
      Service().BackUpForSync();
      Assert.Equal(new[] { "MDSHO-backup-HOMEPC-before-sync-2026-11-15-091304.zip", "MDSHO-backup-HOMEPC-daily-2026-10-03-080000.zip",
        "MDSHO-backup-HOMEPC-update-to-2.2.17-2026-11-15-091204.zip" }, Files());
    }
    #endregion KEEPING
  }
}
