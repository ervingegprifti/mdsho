using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using MDSHO.Data;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Habits of a text box that a user of a note counts on without thinking of them, pinned before the Note window got
  /// another editor: undo steps, the keys that move and delete, the caret and selection, scrolling and pasted line ends.
  /// </summary>
  public class NoteEditorHabitsTests {

    private const string Text = "Restart the server now\r\nThen check the dashboard\r\nCall Sam";
    private const int Line2 = 24, Line3 = 50;

    private static readonly string Long = string.Join("\r\n", Enumerable.Range(1, 80).Select(i => "Line number " + i));

    private static void InEditor(string kind, string text, Action<TextEditWindow, INoteEditor> check) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, kind);
        if (window.IsNote) {
          window.Shortcut.SaveNoteText(text);
          window = TextEditWindow.ForNote(window.Shortcut);
        } else if (window.IsSnippetWindow) {
          window.Shortcut.SaveSnippetText(text);
          window = TextEditWindow.ForSnippet(window.Shortcut);
        } else {
          f.Group.SaveComment(text);
          window = TextEditWindow.ForComment(f.Group);
        }
        LiveHighlightTests.Shown(window, () => check(window, window.Editor));
      });
    }

    private static void Press(INoteEditor editor, Key key, ModifierKeys modifiers = ModifierKeys.None) {
      RawKeys.Press(editor.InputElement, key, modifiers);
    }

    private static void Type(INoteEditor editor, string text) {
      foreach (char c in text) {
        RawKeys.Type(editor.InputElement, c.ToString());
      }
    }

    // ---- Typing over a selection that ends with a line end ----

    // Typed text (and Tab) leaves that line end in place; Enter, paste and Delete take the whole selection.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Typing_over_a_selection_that_ends_with_a_line_end_keeps_the_line_end(string kind) {
      InEditor(kind, "one\r\ntwo\r\nthree", (window, editor) => {
        editor.Select(5, 5);
        Type(editor, "ab");
        Assert.Equal("one\r\nab\r\nthree", editor.Text);
        Assert.Equal(7, editor.CaretIndex);
        Press(editor, Key.Z, ModifierKeys.Control);
        Assert.Equal("one\r\ntwo\r\nthree", editor.Text);
        Assert.Equal(5, editor.SelectionStart);
        Assert.Equal(5, editor.SelectionLength);
        // Only the line end selected: the text goes in before it.
        editor.Select(3, 2);
        Type(editor, "x");
        Assert.Equal("onex\r\ntwo\r\nthree", editor.Text);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Enter_paste_and_delete_take_a_selected_line_end_too(string kind) {
      InEditor(kind, "one\r\ntwo\r\nthree", (window, editor) => {
        editor.Select(5, 5);
        Press(editor, Key.Enter);
        Assert.Equal("one\r\n\r\nthree", editor.Text);
        editor.Text = "one\r\ntwo\r\nthree";
        editor.Select(5, 5);
        RawPaste.Text(editor, "x");
        Assert.Equal("one\r\nxthree", editor.Text);
        editor.Text = "one\r\ntwo\r\nthree";
        editor.Select(5, 5);
        Press(editor, Key.Delete);
        Assert.Equal("one\r\nthree", editor.Text);
      });
    }

    // ---- Undo steps ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Letters_typed_one_after_the_other_undo_in_one_step(string kind) {
      InEditor(kind, "milk", (window, editor) => {
        editor.Select(4, 0);
        Type(editor, " and eggs");
        Press(editor, Key.Z, ModifierKeys.Control);
        Assert.Equal("milk", editor.Text);
        Assert.False(editor.CanUndo);
        Assert.True(editor.CanRedo);
        Press(editor, Key.Y, ModifierKeys.Control);
        Assert.Equal("milk and eggs", editor.Text);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Moving_the_caret_with_a_key_ends_the_undo_step(string kind) {
      InEditor(kind, "milk", (window, editor) => {
        editor.Select(4, 0);
        Type(editor, "ab");
        Press(editor, Key.Home);
        Type(editor, "cd");
        Assert.Equal("cdmilkab", editor.Text);
        Press(editor, Key.Z, ModifierKeys.Control);
        Assert.Equal("milkab", editor.Text);
        Press(editor, Key.Z, ModifierKeys.Control);
        Assert.Equal("milk", editor.Text);
      });
    }

    // Tabs count as typing; Enter, Backspace and a paste are steps of their own.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Enter_backspace_and_paste_are_undo_steps_of_their_own(string kind) {
      InEditor(kind, "milk", (window, editor) => {
        editor.Select(4, 0);
        Type(editor, "ab");
        Press(editor, Key.Tab);
        Type(editor, "c");
        Press(editor, Key.Enter);
        Type(editor, "de");
        Press(editor, Key.Back);
        Press(editor, Key.Back);
        RawPaste.Text(editor, "XY");
        editor.Select(editor.Text.Length, 0);
        Type(editor, "z");
        List<string> steps = new List<string>();
        while (editor.CanUndo && steps.Count < 20) {
          editor.Undo();
          WpfAppHost.Pump();
          steps.Add(editor.Text);
        }
        Assert.Equal(new[] { "milkab\tc\r\nXY", "milkab\tc\r\n", "milkab\tc\r\nd", "milkab\tc\r\nde", "milkab\tc\r\n", "milkab\tc", "milk" }, steps);
      });
    }

    // Undo puts the caret or the selection back where it was before the step.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Delete_over_a_selection_and_the_typing_after_it_undo_apart(string kind) {
      InEditor(kind, "one two", (window, editor) => {
        editor.Select(0, 3);
        Press(editor, Key.Delete);
        Type(editor, "x");
        Press(editor, Key.Z, ModifierKeys.Control);
        Assert.Equal(" two", editor.Text);
        Press(editor, Key.Z, ModifierKeys.Control);
        Assert.Equal("one two", editor.Text);
        Assert.Equal("one", editor.SelectedText);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Typing_over_a_selection_undoes_back_to_it(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(8, 3);
        Type(editor, "a");
        Assert.Equal("Restart a server now", editor.Text.Substring(0, 20));
        Press(editor, Key.Z, ModifierKeys.Control);
        Assert.Equal(Text, editor.Text);
        Assert.Equal("the", editor.SelectedText);
      });
    }

    // ---- Keys ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_home_and_end_keys_go_to_the_ends_of_the_line_and_with_ctrl_of_the_text(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(Line2 + 5, 0);
        Press(editor, Key.End);
        Assert.Equal(Line3 - 2, editor.CaretIndex);
        Press(editor, Key.Home);
        Assert.Equal(Line2, editor.CaretIndex);
        Press(editor, Key.End, ModifierKeys.Control);
        Assert.Equal(Text.Length, editor.CaretIndex);
        Press(editor, Key.Home, ModifierKeys.Control);
        Assert.Equal(0, editor.CaretIndex);
        // Shift+End takes the line end too.
        Press(editor, Key.End, ModifierKeys.Shift);
        Assert.Equal("Restart the server now\r\n", editor.SelectedText);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_arrow_keys_step_over_a_line_end_as_one_place(string kind) {
      InEditor(kind, "one\r\ntwo", (window, editor) => {
        editor.Select(3, 0);
        Press(editor, Key.Right);
        Assert.Equal(5, editor.CaretIndex);
        Press(editor, Key.Left);
        Assert.Equal(3, editor.CaretIndex);
        Press(editor, Key.Down);
        Assert.InRange(editor.CaretIndex, 7, 8);
        editor.Select(5, 0);
        Press(editor, Key.Right, ModifierKeys.Shift);
        Assert.Equal(1, editor.SelectionLength);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Backspace_and_delete_take_a_line_end_as_one_character(string kind) {
      InEditor(kind, "one\r\ntwo", (window, editor) => {
        editor.Select(5, 0);
        Press(editor, Key.Back);
        Assert.Equal("onetwo", editor.Text);
        Press(editor, Key.Z, ModifierKeys.Control);
        editor.Select(3, 0);
        Press(editor, Key.Delete);
        Assert.Equal("onetwo", editor.Text);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_backspace_and_ctrl_delete_take_a_word(string kind) {
      InEditor(kind, "buy fresh milk today", (window, editor) => {
        editor.Select(9, 0);
        Press(editor, Key.Back, ModifierKeys.Control);
        Assert.Equal("buy  milk today", editor.Text);
        editor.Select(5, 0);
        Press(editor, Key.Delete, ModifierKeys.Control);
        Assert.Equal("buy  today", editor.Text);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_arrows_move_by_words(string kind) {
      InEditor(kind, "buy fresh milk", (window, editor) => {
        editor.Select(0, 0);
        Press(editor, Key.Right, ModifierKeys.Control);
        Assert.Equal(4, editor.CaretIndex);
        Press(editor, Key.Right, ModifierKeys.Control | ModifierKeys.Shift);
        Assert.Equal("fresh ", editor.SelectedText);
        Press(editor, Key.Left, ModifierKeys.Control);
        Press(editor, Key.Left, ModifierKeys.Control);
        Assert.Equal(0, editor.CaretIndex);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_arrows_stop_at_the_same_places_around_punctuation_and_line_ends(string kind) {
      string text = "end.  Next-word (x) 12.5\r\n  foo_bar, baz\r\n\r\nlast";
      InEditor(kind, text, (window, editor) => {
        editor.Select(0, 0);
        List<int> right = new List<int>();
        while (editor.CaretIndex < text.Length && right.Count < 30) {
          Press(editor, Key.Right, ModifierKeys.Control);
          right.Add(editor.CaretIndex);
        }
        Assert.Equal(new[] { 3, 6, 10, 11, 16, 17, 18, 20, 22, 23, 24, 28, 31, 32, 35, 37, 40, 42, 44, 48 }, right);
        List<int> left = new List<int>();
        while (editor.CaretIndex > 0 && left.Count < 30) {
          Press(editor, Key.Left, ModifierKeys.Control);
          left.Add(editor.CaretIndex);
        }
        Assert.Equal(new[] { 44, 42, 40, 37, 35, 32, 31, 28, 24, 23, 22, 20, 18, 17, 16, 11, 10, 6, 3, 0 }, left);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_backspace_and_ctrl_delete_take_the_same_pieces(string kind) {
      string text = "end.  Next-word (x) 12.5\r\n  foo_bar, baz\r\n\r\nlast";
      InEditor(kind, text, (window, editor) => {
        editor.Select(text.Length, 0);
        List<int> lengths = new List<int>();
        for (int i = 0; i < 8; i++) {
          Press(editor, Key.Back, ModifierKeys.Control);
          lengths.Add(editor.Text.Length);
        }
        Assert.Equal(new[] { 44, 42, 40, 37, 35, 32, 31, 28 }, lengths);
        editor.Text = text;
        editor.Select(0, 0);
        lengths.Clear();
        for (int i = 0; i < 8; i++) {
          Press(editor, Key.Delete, ModifierKeys.Control);
          lengths.Add(editor.Text.Length);
        }
        Assert.Equal(new[] { 45, 42, 38, 37, 32, 31, 30, 28 }, lengths);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_a_selects_all_and_shift_enter_ends_a_line_too(string kind) {
      InEditor(kind, Text, (window, editor) => {
        Press(editor, Key.A, ModifierKeys.Control);
        Assert.Equal(Text, editor.SelectedText);
        editor.Select(3, 0);
        Press(editor, Key.Enter, ModifierKeys.Shift);
        Assert.Equal("Res\r\ntart", editor.Text.Substring(0, 9));
      });
    }

    // Keys a code editor has that a note must not: they would change the text.
    [Theory]
    [MemberData(nameof(EditorKinds.Note), MemberType = typeof(EditorKinds))]
    public void Keys_of_a_code_editor_change_nothing(string kind) {
      InEditor(kind, "One two\r\n  Three", (window, editor) => {
        editor.Select(0, 3);
        foreach ((Key key, ModifierKeys modifiers) in new[] {
          (Key.D, ModifierKeys.Control | ModifierKeys.Shift), (Key.U, ModifierKeys.Control), (Key.U, ModifierKeys.Control | ModifierKeys.Shift),
          (Key.I, ModifierKeys.Control), (Key.Insert, ModifierKeys.None) }) {
          Press(editor, key, modifiers);
          Assert.Equal("One two\r\n  Three", editor.Text);
        }
      });
    }

    // ---- Ctrl+D duplicates, as in Notepad++ ----

    // No selection: the caret's line goes again below it; the caret stays where it was, on the first line.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_d_duplicates_the_caret_line_below_it(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(Line2 + 5, 0);
        Press(editor, Key.D, ModifierKeys.Control);
        Assert.Equal("Restart the server now\r\nThen check the dashboard\r\nThen check the dashboard\r\nCall Sam", editor.Text);
        Assert.Equal((Line2 + 5, 0), (editor.SelectionStart, editor.SelectionLength));
        // The last line, which has no line end, too.
        editor.Select(editor.Text.Length, 0);
        Press(editor, Key.D, ModifierKeys.Control);
        Assert.EndsWith("\r\nCall Sam\r\nCall Sam", editor.Text);
        Assert.Equal(editor.Text.Length - 10, editor.CaretIndex);
        // An empty line.
        editor.Text = "a\r\n\r\nb";
        editor.Select(3, 0);
        Press(editor, Key.D, ModifierKeys.Control);
        Assert.Equal("a\r\n\r\n\r\nb", editor.Text);
        Assert.Equal(3, editor.CaretIndex);
      });
    }

    // A selection goes again right after itself, and the new copy is selected.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_d_duplicates_a_selection_and_selects_the_copy(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(8, 3);
        Press(editor, Key.D, ModifierKeys.Control);
        Assert.StartsWith("Restart thethe server", editor.Text);
        Assert.Equal((11, 3, "the"), (editor.SelectionStart, editor.SelectionLength, editor.SelectedText));
        // Across lines.
        editor.Text = Text;
        editor.Select(Line2 - 4, 8);
        Press(editor, Key.D, ModifierKeys.Control);
        Assert.Equal("Restart the server now\r\nThenow\r\nThen check the dashboard\r\nCall Sam", editor.Text);
        Assert.Equal((Line2 + 4, 8, "ow\r\nThen"), (editor.SelectionStart, editor.SelectionLength, editor.SelectedText));
      });
    }

    // One undo step takes the copy away and puts the caret back.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_d_is_one_undo_step(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(3, 0);
        Type(editor, "x");
        editor.Select(Line2 + 2, 0);
        Press(editor, Key.D, ModifierKeys.Control);
        Assert.NotEqual("Resxtart the server now\r\nThen check the dashboard\r\nCall Sam", editor.Text);
        Press(editor, Key.Z, ModifierKeys.Control);
        Assert.Equal("Resxtart the server now\r\nThen check the dashboard\r\nCall Sam", editor.Text);
        Press(editor, Key.Y, ModifierKeys.Control);
        Assert.Equal("Resxtart the server now\r\nThen check the dashboard\r\nThen check the dashboard\r\nCall Sam", editor.Text);
      });
    }

    // With Wrap text on, the line is the whole paragraph up to its line end, not the row on screen.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_d_with_wrap_text_duplicates_the_whole_line(string kind) {
      string line = string.Join(" ", Enumerable.Repeat("wrapping words", 40));
      InEditor(kind, line + "\r\nnext", (window, editor) => {
        editor.WrapText = true;
        WpfAppHost.Pump();
        int caret = line.Length - 5;
        Assert.True(editor.GetLineIndexFromCharacterIndex(caret) > 0, "The line should wrap");
        editor.Select(caret, 0);
        Press(editor, Key.D, ModifierKeys.Control);
        Assert.Equal(line + "\r\n" + line + "\r\nnext", editor.Text);
        Assert.Equal(caret, editor.CaretIndex);
      });
    }

    // Enter after an indented line starts at the margin.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Enter_after_an_indented_line_adds_no_indent(string kind) {
      InEditor(kind, "    milk", (window, editor) => {
        editor.Select(8, 0);
        Press(editor, Key.Enter);
        Assert.Equal("    milk\r\n", editor.Text);
      });
    }

    // ---- Caret and selection ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_caret_of_a_selection_is_its_start(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(8, 3);
        Assert.Equal(8, editor.CaretIndex);
        Assert.Equal((8, 3, "the"), (editor.SelectionStart, editor.SelectionLength, editor.SelectedText));
        editor.CaretIndex = 2;
        Assert.Equal((2, 0), (editor.SelectionStart, editor.SelectionLength));
        editor.Select(Text.Length - 3, 100);
        Assert.Equal("Sam", editor.SelectedText);
      });
    }

    // A selection never starts or ends between the two characters of a line end.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void A_selection_never_splits_a_crlf(string kind) {
      InEditor(kind, "one\r\ntwo", (window, editor) => {
        List<(int, int)> seen = new List<(int, int)>();
        foreach ((int start, int length) in new[] { (4, 0), (3, 1), (4, 2), (0, 4), (100, 3), (4, 1) }) {
          editor.Select(start, length);
          seen.Add((editor.SelectionStart, editor.SelectionLength));
        }
        Assert.Equal(new[] { (5, 0), (3, 2), (5, 2), (0, 5), (8, 0), (5, 1) }, seen);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Setting_the_selected_text_replaces_it_and_selects_the_new_text(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(8, 3);
        editor.SelectedText = "that";
        Assert.Equal("Restart that server now", editor.Text.Substring(0, 23));
        Assert.Equal((8, "that"), (editor.SelectionStart, editor.SelectedText));
        editor.Select(0, 0);
        editor.SelectedText = "> ";
        Assert.Equal("> Restart", editor.Text.Substring(0, 9));
        Assert.Equal("> ", editor.SelectedText);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Setting_the_text_puts_the_caret_at_the_start(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(8, 3);
        editor.Text = "other words";
        Assert.Equal((0, 0), (editor.SelectionStart, editor.SelectionLength));
        editor.Text = null;
        Assert.Equal("", editor.Text);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void A_change_of_the_text_is_reported_once_with_what_it_took_out(string kind) {
      InEditor(kind, Text, (window, editor) => {
        int changes = 0, removed = 0;
        editor.TextChanged += (s, e) => { changes++; removed += e.RemovedLength; };
        editor.Select(0, 7);
        editor.SelectedText = "Stop";
        WpfAppHost.Pump();
        Assert.Equal((1, 7), (changes, removed));
        changes = removed = 0;
        editor.Select(0, 4);
        Type(editor, "x");
        Assert.Equal((1, 4), (changes, removed));
        changes = removed = 0;
        int length = editor.Text.Length;
        editor.Text = "new";
        Assert.Equal((1, length), (changes, removed));
        changes = 0;
        editor.Text = "new";
        Assert.Equal(0, changes);
      });
    }

    // ---- Scrolling ----

    // As the window opens: the caret at the end of the text, scrolled into view.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void A_long_text_opens_scrolled_to_the_caret_at_its_end(string kind) {
      InEditor(kind, Long, (window, editor) => {
        Assert.Equal(Long.Length, editor.CaretIndex);
        Assert.True(editor.VerticalOffset > 0, "Scrolled: " + editor.VerticalOffset);
        Assert.Equal(79, editor.GetLastVisibleLineIndex());
        Rect caret = editor.GetRectFromCharacterIndex(Long.Length);
        Assert.True(caret.Bottom <= editor.TextAreaIn(editor.Element).Bottom + 0.5, "Caret: " + caret);
      });
    }

    // The 4th click selects all of a long text and ends up at its end, as a text box does.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Moving_the_caret_or_selecting_brings_it_into_view_and_setting_the_text_goes_to_the_top(string kind) {
      InEditor(kind, Long, (window, editor) => {
        editor.ScrollToHome();
        WpfAppHost.Pump();
        editor.CaretIndex = Long.Length;
        WpfAppHost.Pump();
        double bottom = editor.VerticalOffset;
        Assert.True(bottom > 0);
        editor.CaretIndex = 0;
        WpfAppHost.Pump();
        Assert.Equal(0, editor.VerticalOffset);
        editor.SelectAll();
        WpfAppHost.Pump();
        Assert.Equal(bottom, editor.VerticalOffset, 0);
        editor.Text = Long + "x";
        WpfAppHost.Pump();
        Assert.Equal(0, editor.VerticalOffset);
      });
    }

    // ---- The mouse ----

    [Theory]
    [MemberData(nameof(EditorKinds.Note), MemberType = typeof(EditorKinds))]
    public void A_right_click_keeps_a_selection_under_it_and_else_moves_the_caret_there(string kind) {
      InEditor(kind, "alpha beta\r\ngamma", (window, editor) => {
        editor.Select(0, 5);
        WpfAppHost.Pump();
        Rect inside = editor.GetRectFromCharacterIndex(2), outside = editor.GetRectFromCharacterIndex(8);
        RightClick(editor, new Point(inside.X + 1, inside.Y + 5));
        Assert.Equal((0, 5), (editor.SelectionStart, editor.SelectionLength));
        RightClick(editor, new Point(outside.X + 1, outside.Y + 5));
        Assert.Equal((8, 0), (editor.SelectionStart, editor.SelectionLength));
      });
    }

    private static void RightClick(INoteEditor editor, Point at) {
      RawMouse.Right(editor.Element, at);
      Assert.True(editor.Element.ContextMenu.IsOpen);
      editor.Element.ContextMenu.IsOpen = false;
      WpfAppHost.Pump();
    }

    // ---- Scrolling by typing ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Typing_scrolls_the_caret_into_view(string kind) {
      InEditor(kind, Long, (window, editor) => {
        editor.ScrollToHome();
        editor.Select(Long.Length, 0);
        Type(editor, "!");
        Assert.True(editor.VerticalOffset > 0, "Scrolled: " + editor.VerticalOffset);
        Press(editor, Key.Home, ModifierKeys.Control);
        Assert.Equal(0, editor.VerticalOffset);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Lines_are_counted_from_the_first_to_the_last_one_on_screen(string kind) {
      InEditor(kind, Long, (window, editor) => {
        editor.ScrollToHome();
        WpfAppHost.Pump();
        Assert.Equal(80, editor.LineCount);
        Assert.Equal(0, editor.GetFirstVisibleLineIndex());
        int lastTop = editor.GetLastVisibleLineIndex();
        Assert.InRange(lastTop, 1, 40);
        editor.ScrollToEnd();
        WpfAppHost.Pump();
        Assert.Equal(79, editor.GetLastVisibleLineIndex());
        Assert.InRange(editor.GetFirstVisibleLineIndex(), 80 - lastTop - 3, 79);
        Assert.Equal(Long.IndexOf("Line number 80", StringComparison.Ordinal), editor.GetCharacterIndexFromLineIndex(79));
        Assert.Equal("Line number 80".Length, editor.GetLineLength(79));
        Assert.Equal("Line number 1".Length + 2, editor.GetLineLength(0));
        Assert.Equal(1, editor.GetLineIndexFromCharacterIndex(editor.GetCharacterIndexFromLineIndex(1) - 0));
        Assert.Equal(0, editor.GetLineIndexFromCharacterIndex("Line number 1".Length + 1));
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_text_starts_inside_the_padding_and_its_lines_follow_each_other(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.ScrollToHome();
        WpfAppHost.Pump();
        Rect first = editor.GetRectFromCharacterIndex(0);
        Rect second = editor.GetRectFromCharacterIndex(Line2);
        Assert.Equal(22, first.X, 0);
        Assert.Equal(20, first.Y, 0);
        Assert.Equal(first.X, second.X, 1);
        Assert.Equal(first.Bottom, second.Y, 1);
        Rect end = editor.GetRectFromCharacterIndex(Text.Length);
        Rect last = editor.GetRectFromCharacterIndex(Text.Length - 1, true);
        Assert.Equal(last.X, end.X, 1);
        Assert.Equal(editor.GetRectFromCharacterIndex(Line3).Y, end.Y, 1);
        // The line end is at the end of the text of its line.
        Assert.Equal(editor.GetRectFromCharacterIndex(Line2 - 3, true).X, editor.GetRectFromCharacterIndex(Line2 - 2).X, 1);
      });
    }

    // ---- Pasting ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Pasted_line_ends_stay_as_they_are(string kind) {
      InEditor(kind, "a\r\nb", (window, editor) => {
        editor.Select(4, 0);
        RawPaste.Text(editor, "one\ntwo\rthree");
        Assert.Equal("a\r\nbone\ntwo\rthree", editor.Text);
        Press(editor, Key.Z, ModifierKeys.Control);
        Assert.Equal("a\r\nb", editor.Text);
      });
    }
  }
}
