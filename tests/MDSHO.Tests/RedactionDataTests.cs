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
  /// A note's redacted words are kept in Shortcuts.NoteRedactions, apart from its text, with whether its bars are all the
  /// same length (database version 36). Copies, exports and backups carry both; older exports import with none.
  /// </summary>
  public class RedactionDataTests : IDisposable {
    private const string Text = "Project Falcon\r\nAnna Keller, 555 0142";

    private readonly TempDb db = new TempDb();
    private readonly AppViewModel app = new AppViewModel();
    private readonly PanelViewModel win;
    private readonly string work = Path.Combine(Path.GetTempPath(), "MDSHO.Tests", "redactions-" + Guid.NewGuid().ToString("N"));

    public RedactionDataTests() {
      Directory.CreateDirectory(work);
      win = app.AddPanel("TEST", 0, 0);
    }

    public void Dispose() {
      db.Dispose();
      try { Directory.Delete(work, true); } catch (IOException) { }
    }

    private ShortcutViewModel NewNote() {
      win.NewNoteShortcutCommand.Execute(null);
      ShortcutViewModel note = win.RootShortcuts.Last();
      note.CancelEdit();
      note.Name = "Call notes";
      note.SaveNoteText(Text);
      return note;
    }

    private static string[] Saved(long id) => NoteRedactions.Parse(DataStore.Shortcuts.Get(id).NoteRedactions).ToArray();

    [Fact]
    public void A_new_note_has_no_redactions_and_bars_of_one_length() {
      ShortcutViewModel note = NewNote();
      Shortcut row = DataStore.Shortcuts.Get(note.ID);
      Assert.Equal(("", 1L), (row.NoteRedactions, row.NoteSameLengthBars));
      Assert.Empty(note.RedactedWords);
      Assert.True(note.SameLengthBars);
    }

    [Fact]
    public void Words_are_saved_at_once_apart_from_the_text_and_the_window_is_told() {
      ShortcutViewModel note = NewNote();
      List<string> raised = new List<string>();
      note.PropertyChanged += (s, e) => raised.Add(e.PropertyName);
      note.AddRedactions("Falcon");
      note.AddRedactions("Anna Keller\r\n555 0142");
      Assert.Equal(new[] { "Falcon", "Anna Keller", "555 0142" }, Saved(note.ID));
      Assert.Equal(new[] { "Falcon", "Anna Keller", "555 0142" }, note.RedactedWords);
      Assert.Contains(nameof(ShortcutViewModel.RedactedWords), raised);
      note.RemoveRedaction("FALCON");
      Assert.Equal(new[] { "Anna Keller", "555 0142" }, Saved(note.ID));
      note.ClearRedactions();
      // Emptied, which sync tells from never having had a list.
      Assert.Equal("[]", DataStore.Shortcuts.Get(note.ID).NoteRedactions);
      Assert.Empty(note.RedactedWords);
      Assert.Equal(Text, DataStore.Shortcuts.Get(note.ID).NoteText);
    }

    [Fact]
    public void Adding_and_removing_start_from_the_saved_list_so_a_word_that_sync_brought_stays() {
      ShortcutViewModel note = NewNote();
      note.AddRedactions("Falcon");
      DataStore.Shortcuts.UpdateNoteRedactions(note.ID, NoteRedactions.With(note.NoteRedactions, "48,500"));
      note.AddRedactions("Anna");
      Assert.Equal(new[] { "Falcon", "48,500", "Anna" }, Saved(note.ID));
      Assert.Equal(new[] { "Falcon", "48,500", "Anna" }, note.RedactedWords);
    }

    [Fact]
    public void The_bar_length_is_saved_with_the_note() {
      ShortcutViewModel note = NewNote();
      note.SaveSameLengthBars(false);
      Assert.Equal(0, DataStore.Shortcuts.Get(note.ID).NoteSameLengthBars);
      Assert.False(note.SameLengthBars);
    }

    [Fact]
    public void The_panel_reloaded_and_a_copy_keep_them() {
      ShortcutViewModel note = NewNote();
      note.AddRedactions("Falcon");
      note.SaveSameLengthBars(false);
      ShortcutViewModel again = ViewModelFactory.ShortcutToViewModel(app, null, DataStore.Shortcuts.Get(note.ID));
      ShortcutViewModel copy = ViewModelFactory.CopyShortcut(note, null, win);
      foreach (ShortcutViewModel one in new[] { again, copy }) {
        Assert.Equal(new[] { "Falcon" }, one.RedactedWords);
        Assert.False(one.SameLengthBars);
      }
      Assert.Equal(new[] { "Falcon" }, Saved(copy.ID));
    }

    [Fact]
    public void Saving_the_whole_row_keeps_them() {
      ShortcutViewModel note = NewNote();
      note.AddRedactions("Falcon");
      Shortcut row = DataStore.Shortcuts.Get(note.ID);
      DataStore.Shortcuts.Update(row);
      Assert.Equal(new[] { "Falcon" }, Saved(note.ID));
    }

    [Fact]
    public void Export_and_import_keep_them_and_an_older_export_has_none() {
      ShortcutViewModel note = NewNote();
      note.AddRedactions("Falcon");
      note.SaveSameLengthBars(false);
      string zip = Path.Combine(work, "export.zip");
      DataExporter.Export(zip);
      note.ClearRedactions();
      note.SaveSameLengthBars(true);
      DataImporter.Import(zip, ImportMode.Replace);
      Assert.Equal(new[] { "Falcon" }, Saved(note.ID));
      Assert.Equal(0, DataStore.Shortcuts.Get(note.ID).NoteSameLengthBars);
      using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Update)) {
        JsonNode data = JsonNode.Parse(ReadEntry(archive, "data.json"));
        foreach (JsonNode s in data["shortcuts"].AsArray()) {
          Assert.True(s.AsObject().Remove("noteRedactions"));
          Assert.True(s.AsObject().Remove("noteSameLengthBars"));
        }
        archive.GetEntry("data.json").Delete();
        using (StreamWriter writer = new StreamWriter(archive.CreateEntry("data.json").Open())) {
          writer.Write(data.ToJsonString());
        }
      }
      DataImporter.Import(zip, ImportMode.Replace);
      Shortcut only = Assert.Single(DataStore.Shortcuts.GetAll());
      Assert.Equal(("", 1L), (only.NoteRedactions, only.NoteSameLengthBars));
    }

    [Fact]
    public void A_v35_database_gets_the_columns_without_a_change_of_any_note() {
      ShortcutViewModel note = NewNote();
      long changedAt = DataStore.Shortcuts.Get(note.ID).ChangedAt;
      db.DropSyncTriggers();
      db.Exec("ALTER TABLE Shortcuts DROP COLUMN NoteRedactions; ALTER TABLE Shortcuts DROP COLUMN NoteSameLengthBars; PRAGMA user_version = 35;");
      DataStore.Upgrade();
      Assert.Equal(36, db.Scalar("PRAGMA user_version"));
      Shortcut row = DataStore.Shortcuts.Get(note.ID);
      Assert.Equal((Text, "", 1L, changedAt), (row.NoteText, row.NoteRedactions, row.NoteSameLengthBars, row.ChangedAt));
      Assert.Single(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v35-*"));
    }

    [Theory]
    [InlineData("NoteRedactions")]
    [InlineData("NoteSameLengthBars")]
    public void Both_columns_are_synced(string column) {
      Assert.Equal(SyncScope.Synced, SyncFields.Of("Shortcuts", column)?.Scope);
    }

    [Fact]
    public void The_database_page_lists_version_36_and_both_columns() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "database.md"));
      Assert.Contains("**database version 36**", page);
      Assert.Contains("| 36 | 2.7.0 |", page);
      Assert.Contains("| `NoteRedactions` | TEXT | NOT NULL | `''` |", page);
      Assert.Contains("| `NoteSameLengthBars` | INTEGER | NOT NULL | `1` |", page);
    }

    private static string ReadEntry(ZipArchive archive, string name) {
      using (StreamReader reader = new StreamReader(archive.GetEntry(name).Open())) {
        return reader.ReadToEnd();
      }
    }
  }
}
