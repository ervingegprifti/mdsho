using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Database version 32: a note keeps Show paragraph marks (Shortcuts.NoteShowMarks), off at first, saved at once with
  /// the other More options settings, synced, and kept by copies, exports and imports. Only the Note window has marks:
  /// snippets and comments have no column for them.
  /// </summary>
  public class ParagraphMarksDataTests : IDisposable {
    private readonly TempDb db = new TempDb();
    private readonly string work = Path.Combine(Path.GetTempPath(), "MDSHO.Tests", Guid.NewGuid().ToString("N"));
    private readonly Action<ShortcutViewModel> oldNoteEditor = ShortcutViewModel.OpenNoteEditor;
    private readonly AppViewModel app;
    private readonly PanelViewModel win;

    public ParagraphMarksDataTests() {
      Directory.CreateDirectory(work);
      ShortcutViewModel.OpenNoteEditor = s => { };
      app = new AppViewModel();
      win = app.AddPanel("TEST", 0, 0);
    }

    public void Dispose() {
      ShortcutViewModel.OpenNoteEditor = oldNoteEditor;
      db.Dispose();
      try { Directory.Delete(work, true); } catch (IOException) { }
    }

    private static IShortcutRepository Shortcuts => DataStore.Shortcuts;

    private const string Column = "NoteShowMarks";

    private long ColumnCount(string column) {
      return db.Scalar("SELECT count(*) FROM pragma_table_info('Shortcuts') WHERE name = '" + column + "'");
    }

    private ShortcutViewModel Note() {
      win.NewNoteShortcutCommand.Execute(null);
      ShortcutViewModel note = win.RootShortcuts.Last();
      note.CancelEdit();
      note.Name = "Trip";
      return note;
    }

    private static Shortcut Row(ShortcutViewModel s) => Shortcuts.Get(s.ID);

    private static readonly TextViewOptions MarksOn = TextViewOptions.Default with { ShowMarks = true };

    // ---- Schema ----

    [Fact]
    public void A_new_item_has_marks_off() {
      Assert.False(TextViewOptions.Default.ShowMarks);
      Assert.False(new TextViewOptions().ShowMarks);
      Assert.True(new TextViewOptions(true, false, false, false, true).ShowMarks);
    }

    [Fact]
    public void Version_32_adds_one_note_column_off() {
      Assert.True(AppConstants.DatabaseVersion >= 32);
      Assert.Single(SchemaManager.Migrations, m => m.Version == 32);
      Assert.Equal(1, ColumnCount(Column));
      Assert.Equal("0", db.ScalarText("SELECT dflt_value FROM pragma_table_info('Shortcuts') WHERE name = '" + Column + "'"));
      Assert.Equal(1, db.Scalar("SELECT \"notnull\" FROM pragma_table_info('Shortcuts') WHERE name = '" + Column + "'"));
      // Snippets and comments have no marks, so no column for them.
      Assert.Equal(0, ColumnCount("TextShowMarks"));
      Assert.Equal(0, ColumnCount("CommentShowMarks"));
      Assert.Null(typeof(Shortcut).GetProperty("TextShowMarks"));
      Assert.Null(typeof(Shortcut).GetProperty("CommentShowMarks"));
    }

    [Fact]
    public void A_v31_database_gets_the_column_off_and_keeps_its_rows() {
      ShortcutViewModel note = Note();
      note.SaveNoteText("Hello there");
      long id = note.ID;
      db.DropSyncTriggers();
      db.Exec("ALTER TABLE Shortcuts DROP COLUMN NoteShowMarks; PRAGMA user_version = 31;");
      SqliteConnection.ClearAllPools();
      Assert.Equal(0, ColumnCount(Column));
      DataStore.Upgrade();
      Assert.Equal(AppConstants.DatabaseVersion, db.Scalar("PRAGMA user_version"));
      Assert.Single(Directory.GetFiles(db.Folder, "test.sqlite3.bak-v31-*"));
      Shortcut row = Shortcuts.Get(id);
      Assert.Equal((0L, "Hello there"), (row.NoteShowMarks, row.NoteText));
      // The triggers made again watch the new column.
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5 WHERE ID = " + id);
      Shortcuts.UpdateViewOptions(id, false, MarksOn);
      Assert.NotEqual(5L, Shortcuts.Get(id).ChangedAt);
    }

    [Fact]
    public void Running_the_v32_step_again_changes_nothing() {
      ShortcutViewModel note = Note();
      Shortcuts.UpdateViewOptions(note.ID, false, MarksOn);
      using (SqliteConnection c = db.Open()) {
        SchemaManager.Migrations.Single(m => m.Version == 32).Apply(c);
      }
      Assert.Equal(1, Row(note).NoteShowMarks);
    }

    // ---- Repository ----

    [Fact]
    public void The_note_keeps_its_marks_a_comment_save_leaves_them_and_a_whole_row_write_and_a_copy_keep_them() {
      ShortcutViewModel note = Note();
      Assert.Equal(0L, Row(note).NoteShowMarks);
      Shortcuts.UpdateViewOptions(note.ID, false, MarksOn);
      Assert.Equal(1L, Row(note).NoteShowMarks);
      // The comment's settings have no marks: saving them leaves the note's alone.
      Shortcuts.UpdateViewOptions(note.ID, true, TextViewOptions.Default);
      Assert.Equal(1L, Row(note).NoteShowMarks);
      Shortcuts.Update(Row(note));
      Assert.Equal(1L, Row(note).NoteShowMarks);
      Shortcut copy = Shortcuts.Append(Row(note));
      Assert.Equal(1L, copy.NoteShowMarks);
      Shortcuts.UpdateViewOptions(note.ID, false, TextViewOptions.Default);
      Assert.Equal(0L, Row(note).NoteShowMarks);
    }

    [Fact]
    public void It_is_synced_and_a_change_is_a_change_of_the_button() {
      Assert.Equal(SyncScope.Synced, SyncFields.Of("Shortcuts", Column)?.Scope);
      Assert.Null(SyncFields.Of("Shortcuts", "TextShowMarks"));
      Assert.Null(SyncFields.Of("Shortcuts", "CommentShowMarks"));
      ShortcutViewModel note = Note();
      db.Exec("UPDATE Shortcuts SET ChangedAt = 5, ChangedBy = 'other-pc' WHERE ID = " + note.ID);
      Shortcuts.UpdateViewOptions(note.ID, false, MarksOn);
      Assert.NotEqual(5L, Row(note).ChangedAt);
      Assert.NotEqual("other-pc", Row(note).ChangedBy);
    }

    // ---- Export and import ----

    private static string Entry(string zip, string name) {
      using (ZipArchive z = ZipFile.OpenRead(zip))
      using (StreamReader r = new StreamReader(z.GetEntry(name).Open())) {
        return r.ReadToEnd();
      }
    }

    [Theory]
    [InlineData(ImportMode.Replace)]
    [InlineData(ImportMode.AddAsNew)]
    public void Exports_carry_it_and_an_import_brings_it_back(ImportMode mode) {
      ShortcutViewModel note = Note();
      Shortcuts.UpdateViewOptions(note.ID, false, MarksOn);
      string zip = Path.Combine(work, "a.zip");
      DataExporter.Export(zip);
      JsonNode row = JsonNode.Parse(Entry(zip, "data.json"))["shortcuts"].AsArray().Single(s => (long)s["id"] == note.ID);
      Assert.Equal(1L, (long)row["noteShowMarks"]);
      Assert.Null(row["commentShowMarks"]);
      Shortcuts.UpdateViewOptions(note.ID, false, TextViewOptions.Default);
      DataImporter.Import(zip, mode);
      Shortcut back = Shortcuts.GetAll().Where(s => s.IsNote == 1).OrderBy(s => s.ID).Last();
      Assert.Equal(1L, back.NoteShowMarks);
    }

    [Fact]
    public void An_older_export_without_it_imports_off() {
      ShortcutViewModel note = Note();
      Shortcuts.UpdateViewOptions(note.ID, false, MarksOn);
      string zip = Path.Combine(work, "a.zip");
      DataExporter.Export(zip);
      string old = Path.Combine(work, "old.zip");
      using (ZipArchive src = ZipFile.OpenRead(zip))
      using (ZipArchive dst = ZipFile.Open(old, ZipArchiveMode.Create)) {
        foreach (ZipArchiveEntry e in src.Entries) {
          byte[] bytes;
          using (Stream s = e.Open()) using (MemoryStream ms = new MemoryStream()) { s.CopyTo(ms); bytes = ms.ToArray(); }
          if (e.FullName == "data.json" || e.FullName == "manifest.json") {
            JsonNode n = JsonNode.Parse(Encoding.UTF8.GetString(bytes));
            if (e.FullName == "data.json") {
              foreach (JsonNode s in n["shortcuts"].AsArray()) {
                s.AsObject().Remove("noteShowMarks");
              }
            } else {
              n["schemaVersion"] = 31;
            }
            bytes = new UTF8Encoding(false).GetBytes(n.ToJsonString());
          }
          using (Stream w = dst.CreateEntry(e.FullName).Open()) { w.Write(bytes, 0, bytes.Length); }
        }
      }
      DataImporter.Import(old, ImportMode.Replace);
      Shortcut back = Assert.Single(Shortcuts.GetAll(), s => s.IsNote == 1);
      Assert.Equal(0L, back.NoteShowMarks);
    }

    // ---- View models ----

    [Fact]
    public void The_button_saves_at_once_loads_back_and_a_copy_keeps_it() {
      ShortcutViewModel note = Note();
      note.SaveViewOptions(false, MarksOn);
      Assert.True(note.TextViewOptions.ShowMarks);
      Assert.False(note.CommentViewOptions.ShowMarks);
      ShortcutViewModel loaded = ViewModelFactory.ShortcutToViewModel(app, null, Row(note));
      Assert.True(loaded.TextViewOptions.ShowMarks);
      Assert.False(loaded.CommentViewOptions.ShowMarks);
      ShortcutViewModel copy = ViewModelFactory.CopyShortcut(note, null, win);
      Assert.True(copy.TextViewOptions.ShowMarks);
      Assert.Equal(1L, Row(copy).NoteShowMarks);
    }

    [Fact]
    public void The_database_page_lists_version_32_from_2_2_19() {
      string page = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "database.md"));
      Assert.Contains("**database version 32** (from 2.2.19)", page);
      Assert.Contains("| 32 | 2.2.19 |", page);
      Assert.Contains("`NoteShowMarks`", page);
      Assert.DoesNotContain("CommentShowMarks", page);
      Assert.DoesNotContain("TextShowMarks", page);
      // The marks are a Note window feature only.
      string notes = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "how-to", "notes.md"));
      Assert.Contains("Only the Note window has paragraph marks", notes);
      string firstPanel = File.ReadAllText(Path.Combine(DocsTests.RepoRoot(), "docs", "how-to", "first-panel.md"));
      Assert.DoesNotContain("paragraph marks", firstPanel);
    }
  }

  /// <summary>Which characters get which mark: · space, → tab, ¶ the end of a typed line (not after the last line).</summary>
  public class ParagraphMarksFinderTests {

    [Fact]
    public void The_marks_are_these_characters() {
      Assert.Equal("·", ParagraphMarks.Space);
      Assert.Equal("→", ParagraphMarks.Tab);
      Assert.Equal("¶", ParagraphMarks.LineEnd);
      Assert.Equal("↵", ParagraphMarks.Wrap);
    }

    [Fact]
    public void Spaces_tabs_and_each_line_end_once_but_nothing_after_the_last_line() {
      string text = "a b\tc\r\nd  e\nf\rg";
      Assert.Equal(new[] { (1, "·"), (3, "→"), (5, "¶"), (8, "·"), (9, "·"), (11, "¶"), (13, "¶") },
        ParagraphMarks.Find(text, 0, text.Length).ToArray());
    }

    [Fact]
    public void Only_the_characters_asked_for() {
      string text = "a b\r\nc d\r\ne f";
      Assert.Equal(new[] { (6, "·"), (8, "¶") }, ParagraphMarks.Find(text, 5, 10).ToArray());
      // A range that starts on the \n of a CRLF doesn't mark that line end again.
      Assert.Equal(new[] { (6, "·") }, ParagraphMarks.Find(text, 4, 8).ToArray());
      Assert.Empty(ParagraphMarks.Find("", 0, 0));
      Assert.Empty(ParagraphMarks.Find(text, 3, 3));
    }
  }

  /// <summary>The Show paragraph marks button and menu item of the real Note window, off screen; snippet and Comment windows have neither.</summary>
  public class ParagraphMarksWindowTests {

    private const string MarksText = "a b\tc\r\nd e";

    private static MenuItem Item(ContextMenu menu, string tag) => menu.Items.OfType<MenuItem>().Single(i => i.Tag as string == tag);

    private static void Click(ButtonBase button) {
      button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
      WpfAppHost.Pump();
    }

    private static void Click(MenuItem item) {
      item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
      WpfAppHost.Pump();
    }

    private static ShortcutViewModel NoteOf(LiveHighlightTests.Fixture f) => f.Group.Children.Last();

    private static TextViewOptions Saved(LiveHighlightTests.Fixture f) => NoteOf(f).TextViewOptions;

    private static Button Marks(Window w) => LiveHighlightTests.Named<Button>(w, "ButtonMarks");

    private static void AssertMarks(TextEditWindow window, bool on) {
      Button button = Marks(window);
      string tip = on ? "Hide paragraph marks" : "Show paragraph marks";
      Assert.Equal(on, window.IsShowMarks);
      Assert.Equal(tip, button.ToolTip);
      Assert.Equal(tip, AutomationProperties.GetName(button));
      if (on) {
        Assert.Same(window.FindResource("Theme.TitleButtonPressed"), button.Background);
      } else {
        Assert.Equal(BaseValueSource.Style, DependencyPropertyHelper.GetValueSource(button, Control.BackgroundProperty).BaseValueSource);
        Assert.Empty(window.ParagraphMarks);
      }
    }

    [Fact]
    public void The_button_sits_left_of_Wrap_text_shows_the_pilcrow_and_starts_off() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          Button marks = Marks(window);
          Button wrap = LiveHighlightTests.Named<Button>(window, "ButtonWrap");
          Assert.Same(wrap.Parent, marks.Parent);
          Assert.Equal(Grid.GetColumn(wrap) - 1, Grid.GetColumn(marks));
          Assert.Equal(Visibility.Visible, marks.Visibility);
          Assert.Same(window.FindResource("StyleTitleBarButton"), marks.Style);
          Assert.Equal("¶", marks.Content);
          Assert.Null(marks.ContentTemplate);
          Assert.Equal("Segoe UI", marks.FontFamily.Source);
          Assert.Equal(20.0, marks.FontSize);
          Assert.Equal(FontWeights.SemiBold, marks.FontWeight);
          // The same colour as the other title bar buttons (the note's title text).
          Assert.Equal(((SolidColorBrush)wrap.Foreground).Color, ((SolidColorBrush)marks.Foreground).Color);
          LiveHighlightTests.Named<TextBox>(window, "TextComment").Text = MarksText;
          WpfAppHost.Pump();
          AssertMarks(window, false);
        });
      });
    }

    [Fact]
    public void A_click_shows_the_marks_saves_at_once_and_a_second_click_hides_them() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          LiveHighlightTests.Named<TextBox>(window, "TextComment").Text = MarksText;
          WpfAppHost.Pump();
          Click(Marks(window));
          AssertMarks(window, true);
          Assert.Equal(new[] { (1, "·"), (3, "→"), (5, "¶"), (8, "·") }, window.ParagraphMarks.Select(m => (m.Index, m.Mark)).ToArray());
          Assert.True(Saved(f).ShowMarks);
          Assert.Equal(1, DataStore.Shortcuts.Get(NoteOf(f).ID).NoteShowMarks);
          // The other settings stay as they were.
          Assert.Equal(TextViewOptions.Default with { ShowMarks = true }, Saved(f));
          Click(Marks(window));
          AssertMarks(window, false);
          Assert.False(Saved(f).ShowMarks);
        });
      });
    }

    [Fact]
    public void The_menu_item_sits_under_Wrap_text_with_a_tick_while_on() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          ContextMenu menu = window.BuildTitleMenu();
          MenuItem marks = Item(menu, "Marks");
          Assert.Equal("Show paragraph marks", marks.Header);
          Assert.False(marks.IsChecked);
          TextBlock icon = Assert.IsType<TextBlock>(marks.Icon);
          Assert.Equal("¶", icon.Text);
          Assert.Equal("Segoe UI", icon.FontFamily.Source);
          object[] items = menu.Items.Cast<object>().ToArray();
          Assert.Same(Item(menu, "Wrap"), items[Array.IndexOf(items, marks) - 1]);
          Click(marks);
          AssertMarks(window, true);
          Assert.True(Saved(f).ShowMarks);
          MenuItem again = Item(window.BuildTitleMenu(), "Marks");
          Assert.True(again.IsChecked);
          Click(again);
          AssertMarks(window, false);
          Assert.False(Item(window.BuildTitleMenu(), "Marks").IsChecked);
        });
      });
    }

    [Fact]
    public void A_note_opens_with_its_saved_choice() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow first = LiveHighlightTests.Open(f, "note");
        ShortcutViewModel note = NoteOf(f);
        LiveHighlightTests.Shown(first, () => Click(Marks(first)));
        note.SaveNoteText(MarksText);
        TextEditWindow window = TextEditWindow.ForNote(note);
        LiveHighlightTests.Shown(window, () => {
          AssertMarks(window, true);
          Assert.Contains(window.ParagraphMarks, m => m.Mark == "¶");
        });
      });
    }

    // Snippet and Comment windows look and work as before round 8: no button, no menu item, no marks, and the title bar
    // buttons sit where they were (the collapsed column takes no room).
    [Theory]
    [InlineData("comment")]
    [InlineData("snippet")]
    public void A_snippet_or_comment_window_has_no_marks_button_menu_item_or_marks(string kind) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, kind);
        LiveHighlightTests.Shown(window, () => {
          Button marks = Marks(window);
          Assert.Equal(Visibility.Collapsed, marks.Visibility);
          Assert.Equal(0.0, marks.ActualWidth);
          ContextMenu menu = window.BuildTitleMenu();
          Assert.DoesNotContain(menu.Items.OfType<MenuItem>(), i => i.Tag as string == "Marks");
          Assert.DoesNotContain(menu.Items.OfType<MenuItem>(), i => (i.Header as string ?? "").Contains("paragraph marks"));
          object[] items = menu.Items.Cast<object>().ToArray();
          Assert.Same(Item(menu, "CurrentLine"), items[Array.IndexOf(items, Item(menu, "Wrap")) + 1]);
          LiveHighlightTests.Named<TextBox>(window, "TextComment").Text = MarksText;
          WpfAppHost.Pump();
          Assert.False(window.IsShowMarks);
          Assert.Empty(window.ParagraphMarks);
          Assert.Empty(LiveHighlightTests.Named<Canvas>(window, "MarkLayer").Children);
        });
      });
    }

    // A snippet's row has no marks to keep, even if a note's choice was somehow saved in it.
    [Fact]
    public void A_snippet_never_shows_marks_even_with_the_note_column_set() {
      LiveHighlightTests.WithGroup(f => {
        f.Group.NewSnippetShortcutCommand.Execute(null);
        ShortcutViewModel snippet = f.Group.Children.Last();
        snippet.SaveViewOptions(false, TextViewOptions.Default with { ShowMarks = true });
        snippet.SnippetText = MarksText;
        TextEditWindow window = TextEditWindow.ForSnippet(snippet);
        LiveHighlightTests.Shown(window, () => {
          Assert.False(window.IsShowMarks);
          Assert.Empty(window.ParagraphMarks);
        });
        TextEditWindow comment = TextEditWindow.ForComment(snippet);
        LiveHighlightTests.Shown(comment, () => Assert.False(comment.IsShowMarks));
      });
    }

    [Fact]
    public void Wrapped_lines_end_with_the_wrap_mark_only_while_Wrap_text_is_on() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = string.Join(" ", Enumerable.Repeat("word", 60)) + "\r\nend";
          // Tall enough for every row once wrapped.
          window.Height = 700;
          WpfAppHost.Pump();
          Click(Marks(window));
          Assert.DoesNotContain(window.ParagraphMarks, m => m.Mark == "↵");
          Assert.Single(window.ParagraphMarks, m => m.Mark == "¶");
          Click(LiveHighlightTests.Named<Button>(window, "ButtonWrap"));
          Assert.True(window.IsWrapText);
          int rows = editor.LineCount;
          Assert.True(rows > 2);
          // Every row of the long line on screen but its last ends with ↵, after its last character (rows 0 to rows - 3;
          // the long line's last row ends with its line break, the last row is "end").
          ParagraphMark[] wraps = window.ParagraphMarks.Where(m => m.Mark == "↵").ToArray();
          int firstRow = editor.GetFirstVisibleLineIndex(), lastRow = Math.Min(editor.GetLastVisibleLineIndex(), rows - 3);
          Assert.Equal(lastRow - firstRow + 1, wraps.Length);
          Assert.All(wraps, m => Assert.True(m.Index == editor.GetCharacterIndexFromLineIndex(editor.GetLineIndexFromCharacterIndex(m.Index) + 1) - 1));
          Assert.Single(window.ParagraphMarks, m => m.Mark == "¶");
          Click(LiveHighlightTests.Named<Button>(window, "ButtonWrap"));
          Assert.DoesNotContain(window.ParagraphMarks, m => m.Mark == "↵");
        });
      });
    }

    [Fact]
    public void The_marks_have_the_note_s_title_bar_colour_and_follow_a_change() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        ShortcutViewModel note = f.Group.Children.Last();
        LiveHighlightTests.Shown(window, () => {
          LiveHighlightTests.Named<TextBox>(window, "TextComment").Text = MarksText;
          Click(Marks(window));
          Assert.Equal((Color)ColorConverter.ConvertFromString(NoteColors.DefaultTitleBackground), window.ParagraphMarkColor);
          note.NoteColors.Load("#FF7CC6D6", "#FF0B6F8C", "#FFFFFFFF", "#FFEAF8FB", "#FF134552");
          WpfAppHost.Pump();
          Assert.Equal(Color.FromRgb(0x0B, 0x6F, 0x8C), window.ParagraphMarkColor);
        });
      });
    }

    [Fact]
    public void The_marks_move_with_the_text_size_and_the_font() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = MarksText;
          Click(Marks(window));
          Point before = window.ParagraphMarks.Single(m => m.Mark == "¶").At;
          editor.FontSize = editor.FontSize * 2;
          WpfAppHost.Pump();
          Point bigger = window.ParagraphMarks.Single(m => m.Mark == "¶").At;
          Assert.True(bigger.X > before.X + 10, $"{before} -> {bigger}");
          editor.FontFamily = new FontFamily("Arial");
          WpfAppHost.Pump();
          Assert.NotEqual(bigger, window.ParagraphMarks.Single(m => m.Mark == "¶").At);
        });
      });
    }

    [Fact]
    public void A_long_note_marks_only_the_lines_on_screen_so_typing_and_scrolling_stay_fast() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = string.Join("\r\n", Enumerable.Range(1, 5000).Select(i => "Line " + i + ": the quick\tbrown fox jumps over the lazy dog"));
          WpfAppHost.Pump();
          Click(Marks(window));
          foreach (double offset in new[] { 0.0, 40000.0 }) {
            editor.ScrollToVerticalOffset(offset);
            WpfAppHost.Pump();
            int first = editor.GetCharacterIndexFromLineIndex(editor.GetFirstVisibleLineIndex());
            int lastLine = editor.GetLastVisibleLineIndex();
            int end = editor.GetCharacterIndexFromLineIndex(lastLine) + editor.GetLineLength(lastLine);
            int lines = lastLine - editor.GetFirstVisibleLineIndex() + 1;
            Assert.NotEmpty(window.ParagraphMarks);
            Assert.All(window.ParagraphMarks, m => Assert.InRange(m.Index, first, end - 1));
            // Ten spaces and tabs and one line end per line: at most a couple of places per mark, not the whole note.
            Assert.InRange(window.ParagraphMarkLookups, 1, 30 * lines);
          }
          // Typing redraws once per change, still only the lines on screen.
          editor.ScrollToEnd();
          editor.CaretIndex = editor.Text.Length;
          editor.SelectedText = " x";
          WpfAppHost.Pump();
          Assert.Contains(window.ParagraphMarks, m => m.Index == editor.Text.Length - 2 && m.Mark == "·");
          Assert.InRange(window.ParagraphMarkLookups, 1, 30 * (editor.GetLastVisibleLineIndex() - editor.GetFirstVisibleLineIndex() + 1));
        });
      });
    }

    [Fact]
    public void The_marks_layer_never_takes_the_mouse() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          Canvas layer = LiveHighlightTests.Named<Canvas>(window, "MarkLayer");
          Assert.False(layer.IsHitTestVisible);
          Assert.True(layer.ClipToBounds);
        });
      });
    }
  }
}
