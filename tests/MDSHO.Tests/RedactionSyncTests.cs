using System;
using System.Linq;
using MDSHO.Core;
using MDSHO.Data;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Redacted words between PCs: a word is never lost without the user's doing. Lists changed apart are joined, and an
  /// MDSHO that doesn't know redaction yet, or was only just updated, doesn't empty the list of the others.
  /// </summary>
  public class RedactionSyncTests : IDisposable {
    private static readonly string[] Redaction = { "NoteRedactions", "NoteSameLengthBars" };

    private readonly SyncPcs pcs = new SyncPcs();
    private readonly SyncPc a;
    private readonly SyncPc b;
    private long time;

    public RedactionSyncTests() {
      a = pcs.Add("Home PC");
      b = pcs.Add("Work PC");
      time = pcs.NowMs;
    }

    public void Dispose() => pcs.Dispose();

    // A note both PCs have, with redacted words.
    private string Shared(params string[] words) {
      a.Use();
      Shortcut note = DataStore.Shortcuts.CreateNote(null, a.FirstPanelId);
      DataStore.Shortcuts.UpdateNoteText(note.ID, "Project Falcon, Anna Keller, 48,500");
      note = DataStore.Shortcuts.Get(note.ID);
      if (words.Length > 0) {
        Change(a, note.SyncId, stored => words.Aggregate(stored, NoteRedactions.With));
      }
      SyncAll();
      Assert.Equal(words, b.UnknownColumns.Length == 0 ? Words(b, note.SyncId) : words);
      return note.SyncId;
    }

    // Each change is a second after the one before; the rounds come later still.
    private void Stamp(SyncPc pc, string id) {
      time += 1000;
      pcs.NowMs = Math.Max(pcs.NowMs, time);
      pc.Stamp(id, time);
    }

    private void Change(SyncPc pc, string id, Func<string, string> change) {
      Shortcut note = pc.Button(id);
      DataStore.Shortcuts.UpdateNoteRedactions(note.ID, change(note.NoteRedactions));
      Stamp(pc, id);
    }

    private void Type(SyncPc pc, string id, string text) {
      DataStore.Shortcuts.UpdateNoteText(pc.Button(id).ID, text);
      Stamp(pc, id);
    }

    private static string[] Words(SyncPc pc, string id) => NoteRedactions.Parse(pc.Button(id).NoteRedactions).ToArray();

    private void SyncAll() {
      for (int i = 0; i < 2; i++) {
        foreach (SyncPc pc in pcs.All) {
          pc.Sync();
        }
      }
    }

    private void AllHave(string id, params string[] words) {
      foreach (SyncPc pc in pcs.All) {
        Assert.Equal(words.OrderBy(w => w), Words(pc, id).OrderBy(w => w));
      }
      // And it comes to rest.
      foreach (SyncPc pc in pcs.All) {
        SyncResult again = pc.Sync();
        Assert.False(again.Applied);
        Assert.False(again.Wrote);
      }
    }

    [Fact]
    public void Words_added_apart_on_two_PCs_are_all_kept() {
      string id = Shared("Falcon");
      Change(a, id, s => NoteRedactions.With(s, "Anna"));
      Change(b, id, s => NoteRedactions.With(s, "48,500"));
      SyncAll();
      AllHave(id, "Falcon", "Anna", "48,500");
    }

    [Fact]
    public void The_words_are_kept_too_when_the_newer_change_is_only_to_the_text() {
      string id = Shared();
      Change(a, id, s => NoteRedactions.With(s, "Anna"));
      Type(b, id, "Project Falcon, Anna Keller, 52,000");
      SyncAll();
      AllHave(id, "Anna");
      Assert.Equal("Project Falcon, Anna Keller, 52,000", a.Button(id).NoteText);
    }

    [Fact]
    public void A_word_removed_on_one_PC_goes_on_the_other_and_stays_away() {
      string id = Shared("Falcon", "Anna");
      Change(b, id, s => NoteRedactions.Without(s, "Anna"));
      SyncAll();
      AllHave(id, "Falcon");
      // Several changes before the other PC looks.
      Change(b, id, s => NoteRedactions.Without(s, "Falcon"));
      b.Sync();
      Type(b, id, "Project Falcon");
      b.Sync();
      Type(b, id, "Project Falcon starts");
      SyncAll();
      AllHave(id);
      Type(a, id, "Project Falcon started");
      SyncAll();
      AllHave(id);
    }

    [Fact]
    public void A_word_removed_on_one_PC_comes_back_when_the_other_changed_the_list_apart() {
      string id = Shared("Falcon");
      Change(a, id, s => NoteRedactions.With(s, "Anna"));
      Change(b, id, s => NoteRedactions.Without(s, "Falcon"));
      SyncAll();
      AllHave(id, "Falcon", "Anna");
    }

    [Fact]
    public void Three_PCs_end_with_every_word() {
      SyncPc c = pcs.Add("Laptop");
      string id = Shared("Falcon");
      Change(a, id, s => NoteRedactions.With(s, "Anna"));
      Change(b, id, s => NoteRedactions.With(s, "48,500"));
      Change(c, id, s => NoteRedactions.With(s, "Keller"));
      SyncAll();
      SyncAll();
      AllHave(id, "Falcon", "Anna", "48,500", "Keller");
      Change(c, id, s => NoteRedactions.Without(s, "Anna"));
      SyncAll();
      AllHave(id, "Falcon", "48,500", "Keller");
    }

    [Fact]
    public void An_older_MDSHO_that_saves_the_note_does_not_empty_the_list() {
      b.UnknownColumns = Redaction;
      string id = Shared("Falcon");
      Assert.Empty(Words(b, id));
      Type(b, id, "Project Falcon, phase 2");
      b.Sync();
      SyncResult round = a.Sync();
      Assert.Equal("Project Falcon, phase 2", a.Button(id).NoteText);
      Assert.Equal(new[] { "Falcon" }, Words(a, id));
      // Nothing goes back to the older MDSHO for it: that could clash with its next typing.
      Assert.Equal(b.DeviceId, a.Button(id).ChangedBy);
      Type(b, id, "Project Falcon, phase 3");
      SyncAll();
      Assert.Equal("Project Falcon, phase 3", a.Button(id).NoteText);
      Assert.Equal(new[] { "Falcon" }, Words(a, id));
      Assert.Empty(a.History());
    }

    [Fact]
    public void A_PC_gets_the_words_once_its_MDSHO_is_updated() {
      b.UnknownColumns = Redaction;
      string id = Shared("Falcon");
      b.UnknownColumns = Array.Empty<string>();
      SyncAll();
      AllHave(id, "Falcon");
    }

    [Fact]
    public void A_note_changed_right_after_the_update_does_not_empty_the_list_of_the_others() {
      b.UnknownColumns = Redaction;
      string id = Shared("Falcon");
      b.UnknownColumns = Array.Empty<string>();
      Type(b, id, "Project Falcon, phase 2");
      b.Sync();
      a.Sync();
      Assert.Equal(new[] { "Falcon" }, Words(a, id));
      SyncAll();
      AllHave(id, "Falcon");
      Assert.Equal("Project Falcon, phase 2", a.Button(id).NoteText);
    }
  }
}
