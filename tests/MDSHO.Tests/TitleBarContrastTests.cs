using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.ViewModels;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Paragraph marks have the title bar's colour, so a title bar must stand out from the text background: at least
  /// 1.7:1 (faint hints, not text). Midnight's title bar became #4A5B78 (database step 32 updates the notes and saved
  /// default colours that use the whole preset). Only the Note window has marks, so only note colours count.
  /// </summary>
  public class TitleBarContrastTests {

    internal const double MarksLevel = 1.7;

    internal static double Contrast(Color a, Color b) {
      static double Channel(byte v) {
        double s = v / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
      }
      static double L(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
      double la = L(a), lb = L(b);
      return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    internal static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    [Fact]
    public void Every_preset_title_bar_stands_out_from_its_text_background_enough_for_the_marks() {
      // Halloween's body is see-through (the desktop shows), so no fixed contrast applies. The default note colours
      // (#DFDACB on #F4F3ED, 1.26:1) are not a preset: the owner kept them as they are.
      Assert.All(ColorPresets.All.Where(p => p.Name != "Halloween"), p =>
        Assert.True(Contrast(C(p.TitleBackgroundColor), C(p.BackgroundColor)) >= MarksLevel,
          $"{p.Name}: title bar on text background is {Contrast(C(p.TitleBackgroundColor), C(p.BackgroundColor)):0.00}:1"));
    }

    [Fact]
    public void Midnight_has_a_lighter_slate_title_bar_with_easy_title_text() {
      ColorPreset midnight = ColorPresets.All.Single(p => p.Name == "Midnight");
      Assert.Equal("#FF4A5B78", midnight.TitleBackgroundColor);
      Assert.Equal(("#FF3A4A63", "#FFE8EEF5", "#FF26344A", "#FFDCE6F0"),
        (midnight.BorderColor, midnight.TitleTextColor, midnight.BackgroundColor, midnight.TextColor));
      Assert.True(Contrast(C(midnight.TitleTextColor), C(midnight.TitleBackgroundColor)) >= 4.5);
      Assert.Equal(SchemaManager.OldMidnightTitle, "#FF1B2A41");
      Assert.Equal(SchemaManager.NewMidnightTitle, midnight.TitleBackgroundColor);
    }

    [Fact]
    public void The_default_note_colours_stay_as_they_were() {
      Assert.Equal("#FFDFDACB", NoteColors.DefaultTitleBackground);
      Assert.Equal("#FFF4F3ED", NoteColors.DefaultBackground);
    }
  }

  /// <summary>Database step 32 also moves notes and saved default colours that use the whole Midnight preset to its new title bar.</summary>
  public class MidnightUpgradeTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly Action<ShortcutViewModel> oldNoteEditor = ShortcutViewModel.OpenNoteEditor;
    private readonly AppViewModel app;
    private readonly PanelViewModel win;

    private const string Old = "('#FF3A4A63', '#FF1B2A41', '#FFE8EEF5', '#FF26344A', '#FFDCE6F0')";

    public MidnightUpgradeTests() {
      ShortcutViewModel.OpenNoteEditor = s => { };
      app = new AppViewModel();
      win = app.AddPanel("TEST", 0, 0);
    }

    public void Dispose() {
      ShortcutViewModel.OpenNoteEditor = oldNoteEditor;
      db.Dispose();
    }

    private long Note(string border, string title, string titleText, string back, string text) {
      win.NewNoteShortcutCommand.Execute(null);
      ShortcutViewModel note = win.RootShortcuts.Last();
      note.CancelEdit();
      db.Exec($"UPDATE Shortcuts SET NoteBorderColor = '{border}', NoteTitleBackgroundColor = '{title}', NoteTitleTextColor = '{titleText}', "
        + $"NoteBackgroundColor = '{back}', NoteTextColor = '{text}' WHERE ID = {note.ID}");
      return note.ID;
    }

    private string Title(long id) => db.ScalarText("SELECT NoteTitleBackgroundColor FROM Shortcuts WHERE ID = " + id);

    private void MakeV31() {
      db.DropSyncTriggers();
      db.Exec("ALTER TABLE Shortcuts DROP COLUMN NoteShowMarks; PRAGMA user_version = 31;");
    }

    private void Upgrade() {
      SqliteConnection.ClearAllPools();
      DataStore.Upgrade();
    }

    [Fact]
    public void Notes_with_the_whole_Midnight_preset_get_the_new_title_bar_and_others_keep_theirs() {
      long full = Note("#FF3A4A63", "#FF1B2A41", "#FFE8EEF5", "#FF26344A", "#FFDCE6F0");
      long lower = Note("#ff3a4a63", "#ff1b2a41", "#ffe8eef5", "#ff26344a", "#ffdce6f0");
      long titleOnly = Note("", "#FF1B2A41", "", "", "");
      long otherText = Note("#FF3A4A63", "#FF1B2A41", "#FFE8EEF5", "#FF26344A", "#FFFFFFFF");
      long plain = Note("", "", "", "", "");
      MakeV31();
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5, ChangedBy = 'other-pc'");
      Upgrade();
      Assert.Equal((long)AppConstants.DatabaseVersion, db.Scalar("PRAGMA user_version"));
      Assert.Equal("#FF4A5B78", Title(full));
      Assert.Equal("#FF4A5B78", Title(lower));
      Assert.Equal("#FF1B2A41", Title(titleOnly));
      Assert.Equal("#FF1B2A41", Title(otherText));
      Assert.Equal("", Title(plain));
      // Not stamped as a change of this PC: every PC makes the same change when it upgrades, and a newer stamp would
      // let this whole row win over edits another PC made but this one has not merged yet.
      Assert.Equal(0, db.Scalar("SELECT count(*) FROM Shortcuts WHERE ChangedAt <> 5 OR ChangedBy <> 'other-pc'"));
    }

    [Fact]
    public void Saved_default_colours_with_the_whole_Midnight_preset_get_it_too() {
      db.Exec("DELETE FROM DefaultColors; INSERT INTO DefaultColors (Kind, BorderColor, TitleBackgroundColor, TitleTextColor, BackgroundColor, TextColor) VALUES "
        + "('Note', '#FF3A4A63', '#FF1B2A41', '#FFE8EEF5', '#FF26344A', '#FFDCE6F0'), "
        + "('Window', '#FF3A4A63', '#FF1B2A41', '#FFE8EEF5', '#FF26344A', '#FF000000');");
      MakeV31();
      Upgrade();
      Assert.Equal("#FF4A5B78", db.ScalarText("SELECT TitleBackgroundColor FROM DefaultColors WHERE Kind = 'Note'"));
      Assert.Equal("#FF1B2A41", db.ScalarText("SELECT TitleBackgroundColor FROM DefaultColors WHERE Kind = 'Window'"));
    }

    [Fact]
    public void Running_step_32_again_changes_nothing_more() {
      long full = Note("#FF3A4A63", "#FF4A5B78", "#FFE8EEF5", "#FF26344A", "#FFDCE6F0");
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 32).Apply(c);
      }
      Assert.Equal("#FF4A5B78", Title(full));
    }

    [Fact]
    public void The_database_page_says_step_32_moves_midnight() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "database.md"));
      string row = page.Split('\n').Single(l => l.StartsWith("| 32 | 2.2.19 |"));
      Assert.Contains("#FF1B2A41", row);
      Assert.Contains("#FF4A5B78", row);
    }
  }
}
