using System;
using System.IO;
using MDSHO.Core;
using MDSHO.Data;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// An image that no note's text and no text history shows is deleted: at start-up, before any window opens, and in
  /// an import. One that history still shows, or that another note (a copy) shows, stays.
  /// </summary>
  public class NoteImageCleanupTests : IDisposable {
    private readonly TempDb db = new TempDb();

    public void Dispose() => db.Dispose();

    private static readonly byte[] PngA = { 0x89, 0x50, 0x4E, 0x47, 1 };
    private static readonly byte[] PngB = { 0x89, 0x50, 0x4E, 0x47, 2 };

    private static Shortcut NoteWith(string text) {
      Panel panel = DataStore.Panels.LoadAll()[0];
      Shortcut note = DataStore.Shortcuts.CreateNote(null, panel.ID);
      DataStore.Shortcuts.UpdateNoteText(note.ID, text);
      return DataStore.Shortcuts.Get(note.ID);
    }

    [Fact]
    public void The_image_of_a_deleted_note_goes() {
      string a = DataStore.NoteImages.Add(PngA, 1, 1);
      string b = DataStore.NoteImages.Add(PngB, 1, 1);
      Shortcut gone = NoteWith(NoteImageText.Token(a));
      NoteWith("kept " + NoteImageText.Token(b));
      DataStore.Shortcuts.Delete(gone.ID);
      Assert.Equal(1, DataStore.NoteImages.DeleteUnused());
      Assert.False(DataStore.NoteImages.Exists(a));
      Assert.True(DataStore.NoteImages.Exists(b));
      // Nothing more the second time.
      Assert.Equal(0, DataStore.NoteImages.DeleteUnused());
    }

    [Fact]
    public void An_image_only_the_text_history_shows_stays() {
      string a = DataStore.NoteImages.Add(PngA, 1, 1);
      Shortcut note = NoteWith(NoteImageText.Token(a));
      DataStore.History.Add(new HistoryEntry { ShortcutID = note.ID, Field = HistoryFields.Text, Text = "was " + NoteImageText.Token(a), KeptAt = "x" });
      DataStore.Shortcuts.UpdateNoteText(note.ID, "now plain");
      Assert.Equal(0, DataStore.NoteImages.DeleteUnused());
      Assert.True(DataStore.NoteImages.Exists(a));
    }

    [Fact]
    public void An_image_a_copied_note_shares_stays_when_one_note_goes() {
      string a = DataStore.NoteImages.Add(PngA, 1, 1);
      Shortcut first = NoteWith(NoteImageText.Token(a));
      NoteWith("copy " + NoteImageText.Token(a));
      DataStore.Shortcuts.Delete(first.ID);
      Assert.Equal(0, DataStore.NoteImages.DeleteUnused());
      Assert.True(DataStore.NoteImages.Exists(a));
    }

    [Fact]
    public void An_import_deletes_the_images_nothing_shows() {
      string a = DataStore.NoteImages.Add(PngA, 1, 1);
      NoteWith(NoteImageText.Token(a));
      string unused = DataStore.NoteImages.Add(PngB, 1, 1);
      string zip = Path.Combine(db.Folder, "export.zip");
      DataExporter.Export(zip);
      DataImporter.Import(zip, ImportMode.Replace);
      Assert.True(DataStore.NoteImages.Exists(a));
      Assert.False(DataStore.NoteImages.Exists(unused));
      // Add as new too: this PC's unused image goes.
      DataStore.NoteImages.Add(PngB, 1, 1);
      DataImporter.Import(zip, ImportMode.AddAsNew);
      Assert.True(DataStore.NoteImages.Exists(a));
      Assert.False(DataStore.NoteImages.Exists(unused));
    }

    [Fact]
    public void Start_up_deletes_unused_images_before_any_window_opens() {
      string a = DataStore.NoteImages.Add(PngA, 1, 1);
      MDSHO.App.DeleteUnusedNoteImages();
      Assert.False(DataStore.NoteImages.Exists(a));
      string source = File.ReadAllText(Path.Combine(ThirdPartyNoticesTests.RepoRoot(), "src", "MDSHO.App", "App.xaml.cs"));
      int clean = source.IndexOf("DeleteUnusedNoteImages();", StringComparison.Ordinal);
      Assert.True(clean > 0);
      Assert.True(clean < source.IndexOf("SetWindows();", StringComparison.Ordinal));
      Assert.True(clean > source.IndexOf("if (!DatabaseUpdate())", StringComparison.Ordinal));
    }
  }
}
