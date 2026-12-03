using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json.Nodes;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Database version 30: every panel and every clone has a pin (Keep on top) of its own, in MDSHOWindows.IsTopmost and
  /// MDSHOWindowClones.IsTopmost. Kept over a restart, carried by exports, never synced.
  /// </summary>
  public class PanelPinDataTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly string work = Path.Combine(Path.GetTempPath(), "MDSHO.Tests", Guid.NewGuid().ToString("N"));

    public PanelPinDataTests() { Directory.CreateDirectory(work); }

    public void Dispose() {
      db.Dispose();
      try { Directory.Delete(work, true); } catch (IOException) { }
    }

    private static readonly string[] Tables = { "MDSHOWindows", "MDSHOWindowClones" };

    private long Columns(string table) {
      return db.Scalar("SELECT count(*) FROM pragma_table_info('" + table + "') WHERE name = 'IsTopmost'");
    }

    private static Panel First() { return DataStore.Panels.GetAll().First(); }

    [Fact]
    public void Version_30_adds_the_pin_to_panels_and_clones() {
      Assert.True(AppConstants.DatabaseVersion >= 30);
      Assert.Single(SchemaManager.Migrations, m => m.Version == 30);
      foreach (string table in Tables) {
        Assert.Equal(1, Columns(table));
      }
    }

    [Fact]
    public void A_v29_database_gets_the_columns_off_and_keeps_its_rows() {
      long panel = First().ID;
      PanelClone clone = DataStore.Clones.Create(panel, "S2", 11, 12);
      foreach (string table in Tables) {
        if (Columns(table) == 1) { db.Exec("ALTER TABLE " + table + " DROP COLUMN IsTopmost;"); }
      }
      db.Exec("PRAGMA user_version = 29;");
      DataStore.Upgrade();
      Assert.Equal(AppConstants.DatabaseVersion, db.Scalar("PRAGMA user_version"));
      Assert.Single(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v29-*"));
      foreach (string table in Tables) {
        Assert.Equal(1, Columns(table));
      }
      Assert.False(DataStore.Panels.Get(panel).IsTopmost);
      PanelClone kept = DataStore.Clones.Get(clone.ID);
      Assert.Equal((11L, 12L, false), (kept.Left, kept.Top, kept.IsTopmost));
    }

    [Fact]
    public void Running_the_v30_step_again_changes_nothing() {
      DataStore.Panels.UpdateIsTopmost(First().ID, true);
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 30).Apply(c);
      }
      Assert.True(First().IsTopmost);
    }

    [Fact]
    public void A_new_panel_and_a_new_clone_are_not_pinned_and_each_saves_its_own_pin() {
      Panel one = First();
      Panel two = DataStore.Panels.Create("D", 0, 0);
      PanelClone clone = DataStore.Clones.Create(one.ID, "S2", 1, 2);
      Assert.False(one.IsTopmost || two.IsTopmost || clone.IsTopmost);
      DataStore.Panels.UpdateIsTopmost(one.ID, true);
      Assert.Equal((true, false, false), (DataStore.Panels.Get(one.ID).IsTopmost, DataStore.Panels.Get(two.ID).IsTopmost, DataStore.Clones.Get(clone.ID).IsTopmost));
      // A clone of a pinned panel is not pinned.
      Assert.False(DataStore.Clones.Create(one.ID, "S3", 1, 2).IsTopmost);
      DataStore.Clones.UpdateIsTopmost(clone.ID, true);
      DataStore.Panels.UpdateIsTopmost(one.ID, false);
      Assert.Equal((false, true), (DataStore.Panels.Get(one.ID).IsTopmost, DataStore.Clones.GetForPanel(one.ID)[0].IsTopmost));
    }

    [Fact]
    public void Writing_the_whole_row_keeps_the_pin() {
      long panel = First().ID;
      PanelClone clone = DataStore.Clones.Create(panel, "S2", 1, 2);
      DataStore.Panels.UpdateIsTopmost(panel, true);
      DataStore.Clones.UpdateIsTopmost(clone.ID, true);
      DataStore.Panels.Update(DataStore.Panels.Get(panel));
      DataStore.Clones.Update(DataStore.Clones.Get(clone.ID));
      Assert.True(DataStore.Panels.Get(panel).IsTopmost);
      Assert.True(DataStore.Clones.Get(clone.ID).IsTopmost);
    }

    [Fact]
    public void The_pin_is_local_and_is_not_a_change_of_the_panel() {
      foreach (string table in Tables) {
        Assert.Equal(SyncScope.Local, SyncFields.Of(table, "IsTopmost")?.Scope);
      }
      long panel = First().ID;
      db.Exec("UPDATE MDSHOWindows SET ChangedAt = 5, ChangedBy = 'other-pc'");
      DataStore.Panels.UpdateIsTopmost(panel, true);
      Assert.Equal((5L, "other-pc", true), (First().ChangedAt, First().ChangedBy, First().IsTopmost));
    }

    private static JsonNode Data(string zip) {
      using (ZipArchive z = ZipFile.OpenRead(zip))
      using (StreamReader r = new StreamReader(z.GetEntry("data.json").Open())) {
        return JsonNode.Parse(r.ReadToEnd());
      }
    }

    [Theory]
    [InlineData(ImportMode.Replace)]
    [InlineData(ImportMode.AddAsNew)]
    public void Exports_carry_the_pins_and_an_import_brings_them_back(ImportMode mode) {
      long panel = First().ID;
      PanelClone clone = DataStore.Clones.Create(panel, "S2", 1, 2);
      DataStore.Panels.UpdateIsTopmost(panel, true);
      DataStore.Clones.UpdateIsTopmost(clone.ID, true);
      string before = DataExporter.DataHash();
      string zip = Path.Combine(work, "a.zip");
      DataExporter.Export(zip);
      Assert.True((bool?)Data(zip)["windows"][0]["isTopmost"]);
      Assert.True((bool?)Data(zip)["clones"][0]["isTopmost"]);
      DataStore.Panels.UpdateIsTopmost(panel, false);
      DataStore.Clones.UpdateIsTopmost(clone.ID, false);
      Assert.NotEqual(before, DataExporter.DataHash());
      DataImporter.Import(zip, mode);
      Assert.True(DataStore.Panels.GetAll().OrderBy(p => p.ID).Last().IsTopmost);
      Assert.True(DataStore.Clones.GetAll().Last().IsTopmost);
    }

    [Fact]
    public void An_older_export_without_pins_imports_unpinned() {
      long panel = First().ID;
      DataStore.Clones.Create(panel, "S2", 1, 2);
      string zip = Path.Combine(work, "a.zip");
      DataExporter.Export(zip);
      JsonNode data = Data(zip);
      Assert.True(data["windows"][0].AsObject().Remove("isTopmost"));
      Assert.True(data["clones"][0].AsObject().Remove("isTopmost"));
      using (ZipArchive z = ZipFile.Open(zip, ZipArchiveMode.Update)) {
        z.GetEntry("data.json").Delete();
        using (StreamWriter w = new StreamWriter(z.CreateEntry("data.json").Open())) { w.Write(data.ToJsonString()); }
      }
      DataStore.Panels.UpdateIsTopmost(panel, true);
      DataImporter.Import(zip, ImportMode.Replace);
      Assert.False(First().IsTopmost);
      Assert.False(DataStore.Clones.GetAll().Single().IsTopmost);
    }
  }

  /// <summary>The pin stays on its PC: a panel that arrives by sync is unpinned, and a synced change keeps a pin.</summary>
  public class PanelPinSyncTests : IDisposable {
    private readonly SyncPcs pcs = new SyncPcs();
    private readonly SyncPc a;
    private readonly SyncPc b;

    public PanelPinSyncTests() {
      a = pcs.Add("Home PC");
      b = pcs.Add("Work PC");
    }

    public void Dispose() { pcs.Dispose(); }

    [Fact]
    public void A_pinned_panel_arrives_unpinned_and_a_synced_change_keeps_this_PCs_pin() {
      a.Use();
      DataStore.Panels.UpdateIsTopmost(a.FirstPanelId, true);
      a.Sync();
      b.Sync();
      Panel there = b.Panel(a.FirstPanelSyncId);
      Assert.False(there.IsTopmost);
      b.Use();
      DataStore.Panels.UpdateTitle(there.ID, "Renamed at work");
      b.Sync();
      a.Sync();
      Panel home = a.Panel(a.FirstPanelSyncId);
      Assert.Equal("Renamed at work", home.Title);
      Assert.True(home.IsTopmost);
    }
  }
}
