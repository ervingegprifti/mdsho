using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// 2.2.0, database version 29: Icons (solid or outlined), Single click to open and Show version in title are settings
  /// of the whole app on this PC, no longer columns of each panel. Every panel follows them; they are not synced.
  /// </summary>
  public class GlobalLookSettingsTests : IDisposable {
    private static readonly string[] OldColumns = { "SolidIcons", "SingleClickToOpen", "ShowVersionInTitle" };
    private readonly TempDb db = new TempDb();

    public void Dispose() { db.Dispose(); }

    private long Columns(string column) {
      return db.Scalar("SELECT count(*) FROM pragma_table_info('MDSHOWindows') WHERE name = '" + column + "'");
    }

    // A version 28 database: the three columns back on MDSHOWindows.
    private void MakeV28() {
      db.Exec("ALTER TABLE MDSHOWindows ADD COLUMN SolidIcons INTEGER NOT NULL DEFAULT 1;"
        + "ALTER TABLE MDSHOWindows ADD COLUMN SingleClickToOpen INTEGER NOT NULL DEFAULT 0;"
        + "ALTER TABLE MDSHOWindows ADD COLUMN ShowVersionInTitle INTEGER NOT NULL DEFAULT 1;"
        + "PRAGMA user_version = 28;");
    }

    // ---- Database ----

    [Fact]
    public void Version_29_is_the_database_version() {
      Assert.Equal(29, AppConstants.DatabaseVersion);
      Assert.Single(SchemaManager.Migrations, m => m.Version == 29);
      Assert.Equal(29, db.Scalar("PRAGMA user_version"));
    }

    [Fact]
    public void A_new_database_has_no_look_columns_on_panels() {
      foreach (string column in OldColumns) {
        Assert.Equal(0, Columns(column));
      }
    }

    [Fact]
    public void A_v28_database_takes_the_look_of_the_first_panel_and_drops_the_columns() {
      long first = DataStore.Panels.GetAll().Single().ID;
      DataStore.Panels.Create("D1", 0, 0);
      MakeV28();
      // The panel with the higher ID comes first by SortKey, and has the other values.
      long second = DataStore.Panels.GetAll().Single(w => w.ID != first).ID;
      db.Exec("UPDATE MDSHOWindows SET SortKey = 'a5', SolidIcons = 1, SingleClickToOpen = 0, ShowVersionInTitle = 1 WHERE ID = " + first + ";"
        + "UPDATE MDSHOWindows SET SortKey = 'a1', SolidIcons = 0, SingleClickToOpen = 1, ShowVersionInTitle = 0 WHERE ID = " + second + ";");
      DataStore.Upgrade();
      Assert.Equal(29, db.Scalar("PRAGMA user_version"));
      Assert.Single(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v28-*"));
      foreach (string column in OldColumns) {
        Assert.Equal(0, Columns(column));
      }
      Assert.False(LookSettings.SolidIcons);
      Assert.True(LookSettings.SingleClickToOpen);
      Assert.False(LookSettings.ShowVersionInTitle);
      Assert.Equal("Off", DataStore.AppSettings.Get(LookSettings.SolidIconsKey));
      Assert.Equal("On", DataStore.AppSettings.Get(LookSettings.SingleClickToOpenKey));
      Assert.Equal("Off", DataStore.AppSettings.Get(LookSettings.ShowVersionInTitleKey));
      Assert.Equal(2, DataStore.Panels.GetAll().Count);
    }

    [Fact]
    public void A_v28_database_without_panels_keeps_the_defaults() {
      db.Exec("DELETE FROM MDSHOWindows;");
      MakeV28();
      DataStore.Upgrade();
      foreach (string key in new[] { LookSettings.SolidIconsKey, LookSettings.SingleClickToOpenKey, LookSettings.ShowVersionInTitleKey }) {
        Assert.Null(DataStore.AppSettings.Get(key));
      }
      Assert.True(LookSettings.SolidIcons);
      Assert.False(LookSettings.SingleClickToOpen);
      Assert.True(LookSettings.ShowVersionInTitle);
    }

    [Fact]
    public void Running_the_v29_step_again_changes_nothing() {
      LookSettings.SolidIcons = false;
      using (Microsoft.Data.Sqlite.SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 29).Apply(c);
      }
      Assert.False(LookSettings.SolidIcons);
      Assert.Equal(0, Columns("SolidIcons"));
    }

    [Fact]
    public void The_look_settings_have_their_defaults_and_are_saved() {
      Assert.True(LookSettings.SolidIcons);
      Assert.False(LookSettings.SingleClickToOpen);
      Assert.True(LookSettings.ShowVersionInTitle);
      LookSettings.SolidIcons = false;
      LookSettings.SingleClickToOpen = true;
      LookSettings.ShowVersionInTitle = false;
      Assert.False(LookSettings.SolidIcons);
      Assert.True(LookSettings.SingleClickToOpen);
      Assert.False(LookSettings.ShowVersionInTitle);
    }

    [Fact]
    public void The_look_settings_are_local_and_the_columns_are_gone_from_the_list() {
      foreach (string key in new[] { LookSettings.SolidIconsKey, LookSettings.SingleClickToOpenKey, LookSettings.ShowVersionInTitleKey }) {
        Assert.Equal(SyncScope.Local, SyncFields.Settings.Single(s => s.Key == key).Scope);
      }
      foreach (string column in OldColumns) {
        Assert.Null(SyncFields.Of("MDSHOWindows", column));
      }
    }

    // ---- Panels follow the global values ----

    [Fact]
    public void Setting_the_icons_on_one_panel_sets_them_on_every_panel() {
      AppViewModel app = new AppViewModel();
      PanelViewModel w1 = app.AddPanel("TEST", 0, 0);
      PanelViewModel w2 = app.AddPanel("TEST", 0, 0);
      List<string> raised = new List<string>();
      w2.Appearance.PropertyChanged += (s, e) => raised.Add(e.PropertyName);
      w1.Appearance.SolidIcons = false;
      Assert.False(w2.Appearance.SolidIcons);
      Assert.False(w2.Appearance.Icons.SolidIcons);
      Assert.Contains(nameof(PanelAppearance.SolidIcons), raised);
      Assert.Equal("Off", DataStore.AppSettings.Get(LookSettings.SolidIconsKey));
    }

    [Fact]
    public void Single_click_and_the_version_follow_on_every_panel() {
      AppViewModel app = new AppViewModel();
      PanelViewModel w1 = app.AddPanel("TEST", 0, 0);
      PanelViewModel w2 = app.AddPanel("TEST", 0, 0);
      List<string> titles = new List<string>();
      w2.PropertyChanged += (s, e) => titles.Add(e.PropertyName);
      w1.Appearance.SingleClickToOpen = true;
      w1.Appearance.ShowVersionInTitle = false;
      Assert.True(w2.Appearance.SingleClickToOpen);
      Assert.False(w2.Appearance.ShowVersionInTitle);
      Assert.Contains(nameof(PanelViewModel.TitleDisplay), titles);
      Assert.Equal("On", DataStore.AppSettings.Get(LookSettings.SingleClickToOpenKey));
      Assert.Equal("Off", DataStore.AppSettings.Get(LookSettings.ShowVersionInTitleKey));
    }

    [Fact]
    public void Panels_start_with_the_saved_values() {
      LookSettings.SolidIcons = false;
      LookSettings.SingleClickToOpen = true;
      LookSettings.ShowVersionInTitle = false;
      AppViewModel app = new AppViewModel();
      PanelViewModel w = app.AddPanel("TEST", 0, 0);
      Assert.False(w.Appearance.SolidIcons);
      Assert.False(w.Appearance.Icons.SolidIcons);
      Assert.True(w.Appearance.SingleClickToOpen);
      Assert.False(w.Appearance.ShowVersionInTitle);
    }

    // ---- Export and import ----

    [Fact]
    public void Exports_leave_out_the_old_panel_fields() {
      string zip = Path.Combine(db.Folder, "e.zip");
      DataExporter.Export(zip);
      using (ZipArchive archive = ZipFile.OpenRead(zip))
      using (StreamReader reader = new StreamReader(archive.GetEntry("data.json").Open())) {
        string json = reader.ReadToEnd();
        Assert.DoesNotContain("solidIcons", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("singleClickToOpen", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("showVersionInTitle", json, StringComparison.OrdinalIgnoreCase);
      }
    }

    [Fact]
    public void An_old_export_with_the_panel_fields_imports_and_they_are_ignored() {
      LookSettings.SolidIcons = true;
      string zip = Path.Combine(db.Folder, "e.zip");
      DataExporter.Export(zip);
      // Put the old fields back into the panels of data.json.
      string json;
      using (ZipArchive archive = ZipFile.OpenRead(zip))
      using (StreamReader reader = new StreamReader(archive.GetEntry("data.json").Open())) {
        json = reader.ReadToEnd();
      }
      json = json.Replace("\"title\":", "\"solidIcons\": false, \"singleClickToOpen\": true, \"showVersionInTitle\": false, \"title\":");
      Assert.Contains("\"solidIcons\": false", json);
      using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Update)) {
        archive.GetEntry("data.json").Delete();
        using (StreamWriter writer = new StreamWriter(archive.CreateEntry("data.json").Open())) {
          writer.Write(json);
        }
      }
      DataImporter.Import(zip, ImportMode.Replace);
      Assert.Single(DataStore.Panels.GetAll());
      Assert.True(LookSettings.SolidIcons);
      Assert.False(LookSettings.SingleClickToOpen);
      Assert.True(LookSettings.ShowVersionInTitle);
    }
  }

  /// <summary>Sync and the look settings: they stay on each PC.</summary>
  public class GlobalLookSyncTests : IDisposable {
    private readonly SyncPcs pcs = new SyncPcs();
    private readonly SyncPc a;
    private readonly SyncPc b;

    public GlobalLookSyncTests() {
      a = pcs.Add("Home PC");
      b = pcs.Add("Work PC");
    }

    public void Dispose() { pcs.Dispose(); }

    [Fact]
    public void Panel_items_still_carry_fixed_look_fields_for_older_MDSHO() {
      a.Use();
      LookSettings.SolidIcons = false;
      LookSettings.SingleClickToOpen = true;
      LookSettings.ShowVersionInTitle = false;
      a.Sync();
      string packs = Path.Combine(pcs.Folder, a.DeviceId, SyncFolder.PacksName);
      string panel = Directory.GetFiles(packs).Select(File.ReadAllBytes).Select(SyncFolder.ReadItemPack).Where(p => p != null)
        .SelectMany(p => p.Values).Select(System.Text.Encoding.UTF8.GetString).Single(t => t.Contains("\"kind\": \"panel\""));
      using (JsonDocument doc = JsonDocument.Parse(panel)) {
        JsonElement fields = doc.RootElement.GetProperty("fields");
        Assert.Equal(1, fields.GetProperty("SolidIcons").GetInt64());
        Assert.Equal(0, fields.GetProperty("SingleClickToOpen").GetInt64());
        Assert.Equal(1, fields.GetProperty("ShowVersionInTitle").GetInt64());
      }
    }

    [Fact]
    public void A_panel_from_another_PC_comes_in_and_leaves_this_PCs_look_alone() {
      b.Use();
      LookSettings.SolidIcons = false;
      LookSettings.SingleClickToOpen = true;
      LookSettings.ShowVersionInTitle = false;
      a.Sync();
      b.Sync();
      b.Use();
      Assert.Equal(2, DataStore.Panels.GetAll().Count);
      Assert.False(LookSettings.SolidIcons);
      Assert.True(LookSettings.SingleClickToOpen);
      Assert.False(LookSettings.ShowVersionInTitle);
    }
  }
}
