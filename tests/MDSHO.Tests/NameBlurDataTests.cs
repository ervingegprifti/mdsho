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
using Microsoft.Data.Sqlite;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Database version 37: a panel, a group or a button keeps whether its name is blurred on this PC, in
  /// MDSHOWindows.NameBlur and Shortcuts.NameBlur (0 = follows what it is in, 1 = blurred, 2 = shown). Kept over a
  /// restart, carried by exports, never synced.
  /// </summary>
  public class NameBlurDataTests : IDisposable {
    private static readonly string[] Tables = { "MDSHOWindows", "Shortcuts" };
    private readonly TempDb db = new TempDb();
    private readonly string work = Path.Combine(Path.GetTempPath(), "MDSHO.Tests", "blur-" + Guid.NewGuid().ToString("N"));
    private readonly long panel;
    private readonly long note;

    public NameBlurDataTests() {
      Directory.CreateDirectory(work);
      panel = DataStore.Panels.GetAll().Single().ID;
      note = DataStore.Shortcuts.CreateNote(null, panel).ID;
    }

    public void Dispose() {
      db.Dispose();
      try { Directory.Delete(work, true); } catch (IOException) { }
    }

    private long Columns(string table) => db.Scalar("SELECT count(*) FROM pragma_table_info('" + table + "') WHERE name = 'NameBlur'");
    private long PanelBlur() => DataStore.Panels.GetAll().OrderBy(p => p.ID).Last().NameBlur;
    private long NoteBlur() => DataStore.Shortcuts.GetAll().OrderBy(s => s.ID).Last().NameBlur;

    [Fact]
    public void Version_37_adds_the_blur_to_panels_and_buttons() {
      Assert.Single(SchemaManager.Migrations, m => m.Version == 37);
      Assert.All(Tables, table => Assert.Equal(1, Columns(table)));
      Assert.Equal((0L, 0L), (PanelBlur(), NoteBlur()));
    }

    [Fact]
    public void A_v36_database_gets_the_columns_not_set_and_its_rows_do_not_count_as_changed() {
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5, ChangedBy = 'other-pc'");
      db.DropSyncTriggers();
      foreach (string table in Tables.Where(t => Columns(t) == 1)) {
        db.Exec("ALTER TABLE " + table + " DROP COLUMN NameBlur;");
      }
      db.Exec("PRAGMA user_version = 36;");
      DataStore.Upgrade();
      Assert.Equal(AppConstants.DatabaseVersion, db.Scalar("PRAGMA user_version"));
      Assert.All(Tables, table => Assert.Equal(1, Columns(table)));
      Shortcut row = DataStore.Shortcuts.Get(note);
      Assert.Equal((0L, 5L, "other-pc", "New note"), (row.NameBlur, row.ChangedAt, row.ChangedBy, row.Name));
      Assert.Single(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v36-*"));
    }

    [Fact]
    public void Running_the_v37_step_again_changes_nothing() {
      DataStore.Panels.UpdateNameBlur(panel, NameBlurs.Blurred);
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 37).Apply(c);
      }
      Assert.Equal(NameBlurs.Blurred, PanelBlur());
    }

    [Fact]
    public void The_blur_is_local_and_is_not_a_change_of_the_item() {
      Assert.All(Tables, table => Assert.Equal(SyncScope.Local, SyncFields.Of(table, "NameBlur")?.Scope));
      db.Exec("UPDATE MDSHOWindows SET ChangedAt = 5, ChangedBy = 'other-pc'; UPDATE Shortcuts SET ChangedAt = 6, ChangedBy = 'other-pc';");
      DataStore.Panels.UpdateNameBlur(panel, NameBlurs.Blurred);
      DataStore.Shortcuts.UpdateNameBlur(note, NameBlurs.Shown);
      Panel p = DataStore.Panels.Get(panel);
      Shortcut n = DataStore.Shortcuts.Get(note);
      Assert.Equal((NameBlurs.Blurred, 5L, "other-pc"), (p.NameBlur, p.ChangedAt, p.ChangedBy));
      Assert.Equal((NameBlurs.Shown, 6L, "other-pc"), (n.NameBlur, n.ChangedAt, n.ChangedBy));
    }

    [Fact]
    public void Writing_the_whole_row_keeps_the_blur() {
      DataStore.Panels.UpdateNameBlur(panel, NameBlurs.Blurred);
      DataStore.Shortcuts.UpdateNameBlur(note, NameBlurs.Shown);
      DataStore.Panels.Update(DataStore.Panels.Get(panel));
      DataStore.Shortcuts.Update(DataStore.Shortcuts.Get(note));
      Assert.Equal((NameBlurs.Blurred, NameBlurs.Shown), (PanelBlur(), NoteBlur()));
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
    public void Exports_carry_the_blur_and_an_import_brings_it_back(ImportMode mode) {
      DataStore.Panels.UpdateNameBlur(panel, NameBlurs.Blurred);
      DataStore.Shortcuts.UpdateNameBlur(note, NameBlurs.Shown);
      string zip = Path.Combine(work, "a.zip");
      DataExporter.Export(zip);
      DataStore.Panels.UpdateNameBlur(panel, NameBlurs.NotSet);
      DataStore.Shortcuts.UpdateNameBlur(note, NameBlurs.NotSet);
      DataImporter.Import(zip, mode);
      Assert.Equal((NameBlurs.Blurred, NameBlurs.Shown), (PanelBlur(), NoteBlur()));
    }

    [Fact]
    public void An_older_export_imports_with_every_name_shown() {
      string zip = Path.Combine(work, "a.zip");
      DataExporter.Export(zip);
      JsonNode data = Data(zip);
      Assert.True(data["windows"][0].AsObject().Remove("nameBlur"));
      Assert.True(data["shortcuts"][0].AsObject().Remove("nameBlur"));
      using (ZipArchive z = ZipFile.Open(zip, ZipArchiveMode.Update)) {
        z.GetEntry("data.json").Delete();
        using (StreamWriter w = new StreamWriter(z.CreateEntry("data.json").Open())) { w.Write(data.ToJsonString()); }
      }
      DataStore.Panels.UpdateNameBlur(panel, NameBlurs.Blurred);
      DataImporter.Import(zip, ImportMode.Replace);
      Assert.Equal((0L, 0L), (PanelBlur(), NoteBlur()));
    }

    [Fact]
    public void The_database_page_lists_version_37_and_both_columns() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "database.md"));
      Assert.Contains("**database version 37**", page);
      Assert.Contains("| 37 | 2.8.0 |", page);
      Assert.Equal(2, page.Split('\n').Count(l => l.StartsWith("| `NameBlur` | INTEGER | NOT NULL | `0` |", StringComparison.Ordinal)));
    }
  }

  /// <summary>The blur stays on its PC, and no change that comes by sync uncovers a name here.</summary>
  public class NameBlurSyncTests : IDisposable {
    private readonly SyncPcs pcs = new SyncPcs();
    private readonly SyncPc a;
    private readonly SyncPc b;
    private long time;

    public NameBlurSyncTests() {
      a = pcs.Add("Home PC");
      b = pcs.Add("Work PC");
      time = pcs.NowMs;
    }

    public void Dispose() => pcs.Dispose();

    private void SyncAll() {
      for (int i = 0; i < 2; i++) {
        a.Sync();
        b.Sync();
      }
    }

    private void Stamp(SyncPc pc, string id) {
      time += 1000;
      pcs.NowMs = Math.Max(pcs.NowMs, time);
      pc.Stamp(id, time);
    }

    private static Shortcut Group(SyncPc pc, long? group, long? panel) {
      pc.Use();
      return DataStore.Shortcuts.Get(DataStore.Shortcuts.CreateGroup(group, panel).ID);
    }

    private static Shortcut Note(SyncPc pc, long? group, long? panel) {
      pc.Use();
      return DataStore.Shortcuts.Get(DataStore.Shortcuts.CreateNote(group, panel).ID);
    }

    private static void Blur(SyncPc pc, string id, long value) => DataStore.Shortcuts.UpdateNameBlur(pc.Button(id).ID, value);
    private static void BlurPanel(SyncPc pc, string id, long value) => DataStore.Panels.UpdateNameBlur(pc.Panel(id).ID, value);

    // Moved on this PC to a group or to the top of a panel.
    private void Move(SyncPc pc, string id, string group, string panel) {
      long? g = group == null ? null : pc.Button(group).ID;
      long? p = panel == null ? null : pc.Panel(panel).ID;
      DataStore.Shortcuts.UpdateParentShortcutIDAndParentWindowID(pc.Button(id).ID, g, p);
      Stamp(pc, id);
    }

    [Fact]
    public void A_blur_is_not_sent_and_a_synced_change_keeps_this_PCs_blur() {
      string panel = a.FirstPanelSyncId;
      string note = Note(a, null, a.FirstPanelId).SyncId;
      SyncAll();
      BlurPanel(a, panel, NameBlurs.Blurred);
      Blur(a, note, NameBlurs.Shown);
      Assert.False(a.Sync().Wrote);
      Assert.False(b.Sync().Applied);
      Assert.Equal((0L, 0L), (b.Panel(panel).NameBlur, b.Button(note).NameBlur));
      DataStore.Shortcuts.UpdateName(b.Button(note).ID, "Renamed at work");
      Stamp(b, note);
      DataStore.Panels.UpdateTitle(b.Panel(panel).ID, "Panel at work");
      Stamp(b, panel);
      SyncAll();
      Assert.Equal(("Renamed at work", NameBlurs.Shown), (a.Button(note).Name, a.Button(note).NameBlur));
      Assert.Equal(("Panel at work", NameBlurs.Blurred), (a.Panel(panel).Title, a.Panel(panel).NameBlur));
    }

    [Fact]
    public void A_button_moved_on_another_PC_out_of_a_blurred_panel_stays_blurred_here() {
      string from = a.FirstPanelSyncId;
      a.Use();
      string to = DataStore.Panels.Get(DataStore.Panels.Create("S", 0, 0).ID).SyncId;
      string note = Note(a, null, a.FirstPanelId).SyncId;
      SyncAll();
      BlurPanel(a, from, NameBlurs.Blurred);
      Move(b, note, null, to);
      SyncAll();
      Assert.Equal(a.Panel(to).ID, a.Button(note).ParentWindowID);
      Assert.Equal(NameBlurs.Blurred, a.Button(note).NameBlur);
      Assert.Equal(0, b.Button(note).NameBlur);
      // Marking it is no change to send.
      Assert.False(a.Sync().Wrote);
    }

    [Fact]
    public void A_group_moved_on_another_PC_takes_its_blur_along_and_its_buttons_follow_it() {
      string from = a.FirstPanelSyncId;
      a.Use();
      string to = DataStore.Panels.Get(DataStore.Panels.Create("S", 0, 0).ID).SyncId;
      Shortcut group = Group(a, null, a.FirstPanelId);
      string inside = Note(a, group.ID, null).SyncId;
      string shown = Note(a, group.ID, null).SyncId;
      SyncAll();
      BlurPanel(a, from, NameBlurs.Blurred);
      Blur(a, shown, NameBlurs.Shown);
      Move(b, group.SyncId, null, to);
      SyncAll();
      Assert.Equal((NameBlurs.Blurred, 0L, NameBlurs.Shown), (a.Button(group.SyncId).NameBlur, a.Button(inside).NameBlur, a.Button(shown).NameBlur));
    }

    [Fact]
    public void A_shown_button_moved_on_another_PC_into_a_blurred_group_is_blurred_here() {
      string panel = a.FirstPanelSyncId;
      string group = Group(a, null, a.FirstPanelId).SyncId;
      string note = Note(a, null, a.FirstPanelId).SyncId;
      SyncAll();
      BlurPanel(a, panel, NameBlurs.Blurred);
      Blur(a, note, NameBlurs.Shown);
      Move(b, note, group, null);
      SyncAll();
      Assert.Equal((a.Button(group).ID, 0L), (a.Button(note).ParentShortcutID, a.Button(note).NameBlur));
    }

    [Fact]
    public void A_button_moved_out_of_a_blurred_group_that_another_PC_deletes_stays_blurred() {
      string group = Group(a, null, a.FirstPanelId).SyncId;
      string note = Note(a, a.Button(group).ID, null).SyncId;
      SyncAll();
      Blur(a, group, NameBlurs.Blurred);
      Move(b, note, null, a.FirstPanelSyncId);
      DataStore.Shortcuts.Delete(b.Button(group).ID);
      SyncAll();
      Assert.Null(a.Button(group));
      Assert.Equal(NameBlurs.Blurred, a.Button(note).NameBlur);
    }

    [Fact]
    public void A_shown_button_that_only_changes_place_among_its_siblings_stays_shown() {
      string panel = a.FirstPanelSyncId;
      string one = Note(a, null, a.FirstPanelId).SyncId;
      string two = Note(a, null, a.FirstPanelId).SyncId;
      SyncAll();
      BlurPanel(a, panel, NameBlurs.Blurred);
      Blur(a, one, NameBlurs.Shown);
      DataStore.Shortcuts.UpdatePositions(new[] { b.Button(two).ID, b.Button(one).ID });
      Stamp(b, one);
      Stamp(b, two);
      SyncAll();
      Assert.Equal((NameBlurs.Shown, 0L), (a.Button(one).NameBlur, a.Button(two).NameBlur));
    }

    [Fact]
    public void A_panel_that_arrives_starts_blurred_only_when_every_panel_here_is() {
      SyncAll();
      string first = NewPanel(b);
      SyncAll();
      Assert.Equal(0, a.Panel(first).NameBlur);
      foreach (Panel p in a.Panels()) {
        DataStore.Panels.UpdateNameBlur(p.ID, NameBlurs.Blurred);
      }
      string second = NewPanel(b);
      string note = Note(b, null, b.Panel(second).ID).SyncId;
      SyncAll();
      Assert.Equal((NameBlurs.Blurred, 0L), (a.Panel(second).NameBlur, a.Button(note).NameBlur));
      Assert.Equal(0, b.Panel(second).NameBlur);
    }

    private static string NewPanel(SyncPc pc) {
      pc.Use();
      return DataStore.Panels.Get(DataStore.Panels.Create("S", 0, 0).ID).SyncId;
    }
  }
}
