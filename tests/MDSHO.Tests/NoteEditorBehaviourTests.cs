using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MDSHO.Data;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// How the editor of a Note window behaves, whatever control does the editing: keys, undo, clicks, drags, wrapped lines,
  /// saving and pasting.
  /// </summary>
  public class NoteEditorBehaviourTests {

    private const string Text = "Restart the server now\r\nThen check the dashboard\r\nCall Sam";
    private const int Line2 = 24, Line3 = 50;

    private static void InEditor(string kind, string text, Action<TextEditWindow, INoteEditor> check) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = Reopen(f, LiveHighlightTests.Open(f, kind), text);
        LiveHighlightTests.Shown(window, () => check(window, window.Editor));
      });
    }

    // A window opened on saved text, as the user opens a note that has some.
    private static TextEditWindow Reopen(LiveHighlightTests.Fixture f, TextEditWindow window, string text) {
      if (window.IsNote) {
        window.Shortcut.SaveNoteText(text);
        return TextEditWindow.ForNote(window.Shortcut);
      }
      if (window.IsSnippetWindow) {
        window.Shortcut.SaveSnippetText(text);
        return TextEditWindow.ForSnippet(window.Shortcut);
      }
      f.Group.SaveComment(text);
      return TextEditWindow.ForComment(f.Group);
    }

    private static Rect At(INoteEditor editor, int index) => editor.GetRectFromCharacterIndex(index);

    private static double MidY(INoteEditor editor, int index) {
      Rect r = At(editor, index);
      return r.Y + r.Height / 2;
    }

    private static int Pace => RawMouse.DoubleClickTime * 2 / 5;

    // Comments and snippets stay plain text boxes, whatever a note edits with.
    [Theory]
    [InlineData("comment")]
    [InlineData("snippet")]
    public void A_comment_or_snippet_window_edits_with_its_text_box(string kind) {
      InEditor(kind, "ab", (window, editor) => {
        Assert.IsType<TextBoxEditor>(editor);
        Assert.Same(LiveHighlightTests.Named<TextBox>(window, "TextComment"), editor.Element);
        Assert.Same(editor.Element, editor.InputElement);
      });
    }

    // Only the Note window has the other editor, in the text box's place, under the same names.
    [Fact]
    public void A_note_window_edits_with_AvalonEdit_and_has_no_text_box_for_its_text() {
      InEditor("note", "ab", (window, editor) => {
        Assert.IsType<AvalonNoteEditor>(editor);
        ICSharpCode.AvalonEdit.TextEditor box = Assert.IsAssignableFrom<ICSharpCode.AvalonEdit.TextEditor>(editor.Element);
        Assert.Same(box, window.FindName("TextComment"));
        Assert.Same(box.TextArea, editor.InputElement);
        Assert.Empty(LiveHighlightTests.Named<Grid>(window, "Body").Children.OfType<TextBox>());
        Assert.Equal("Note", System.Windows.Automation.AutomationProperties.GetName(editor.Element));
        Assert.Equal("Note", System.Windows.Automation.AutomationProperties.GetName(editor.InputElement));
        Assert.Equal("TextComment", System.Windows.Automation.AutomationProperties.GetAutomationId(editor.InputElement));
      });
    }

    // ---- Keys ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_tab_key_types_a_tab_at_the_caret(string kind) {
      InEditor(kind, "ab", (window, editor) => {
        editor.Select(1, 0);
        RawKeys.Press(editor.InputElement, Key.Tab);
        Assert.Equal("a\tb", editor.Text);
        Assert.Equal(2, editor.CaretIndex);
        Assert.True(editor.IsKeyboardFocused);
      });
    }

    // Not an indent: the selected lines are replaced by one tab. A selection that ends just after a line end leaves
    // that line end.
    [Theory]
    [InlineData("note", Line3 - 3, "Res\t\r\nCall Sam")]
    [InlineData("note", Line3 + 2 - 3, "Res\tll Sam")]
    public void The_tab_key_over_selected_lines_replaces_them_with_a_tab(string kind, int length, string expected) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(3, length);
        RawKeys.Press(editor.InputElement, Key.Tab);
        Assert.Equal(expected, editor.Text);
        Assert.Equal(4, editor.CaretIndex);
        Assert.Equal(0, editor.SelectionLength);
      });
    }

    // The title bar buttons never take the focus, so in the window as it is Ctrl+Tab has nowhere to go.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_tab_types_nothing(string kind) {
      InEditor(kind, "ab", (window, editor) => {
        editor.Select(1, 0);
        RawKeys.Press(editor.InputElement, Key.Tab, ModifierKeys.Control);
        Assert.Equal("ab", editor.Text);
        Assert.True(editor.IsKeyboardFocused);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_tab_moves_the_focus_out_of_the_text_when_something_else_can_take_it(string kind) {
      InEditor(kind, "ab", (window, editor) => {
        Button other = new Button();
        Grid root = LiveHighlightTests.Named<Grid>(window, "RootGrid");
        root.Children.Add(other);
        WpfAppHost.Pump();
        editor.Select(1, 0);
        RawKeys.Press(editor.InputElement, Key.Tab, ModifierKeys.Control);
        Assert.True(other.IsKeyboardFocused);
        Assert.Equal("ab", editor.Text);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_enter_key_ends_the_line_with_crlf_like_the_rest_of_the_text(string kind) {
      InEditor(kind, "one\r\ntwo", (window, editor) => {
        editor.Select(3, 0);
        RawKeys.Press(editor.InputElement, Key.Enter);
        Assert.Equal("one\r\n\r\ntwo", editor.Text);
        Assert.Equal(5, editor.CaretIndex);
        window.SaveNoteNow();
        Assert.Equal("one\r\n\r\ntwo", Saved(window));
      });
    }

    // The new line is CRLF, and the line ends already there stay as they are.
    [Theory]
    [MemberData(nameof(EditorKinds.Note), MemberType = typeof(EditorKinds))]
    public void The_enter_key_in_a_text_with_other_line_ends_keeps_them_and_types_crlf(string kind) {
      InEditor(kind, "one\ntwo\nthree", (window, editor) => {
        editor.Select(13, 0);
        RawKeys.Press(editor.InputElement, Key.Enter);
        Assert.Equal("one\ntwo\nthree\r\n", editor.Text);
        window.SaveNoteNow();
        Assert.Equal("one\ntwo\nthree\r\n", Saved(window));
      });
    }

    private static string Saved(TextEditWindow window) {
      MDSHO.Core.Shortcut row = DataStore.Shortcuts.Get(window.Shortcut.ID);
      return window.IsNote ? row.NoteText : window.IsSnippetWindow ? row.SnippetText : row.Comment;
    }

    // ---- Undo and redo ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Ctrl_z_takes_typing_back_and_ctrl_y_puts_it_again(string kind) {
      InEditor(kind, "milk", (window, editor) => {
        editor.Select(4, 0);
        RawKeys.Type(editor.InputElement, " and eggs");
        Assert.Equal("milk and eggs", editor.Text);
        RawKeys.Press(editor.InputElement, Key.Z, ModifierKeys.Control);
        Assert.Equal("milk", editor.Text);
        RawKeys.Press(editor.InputElement, Key.Y, ModifierKeys.Control);
        Assert.Equal("milk and eggs", editor.Text);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void A_window_just_opened_has_nothing_to_undo(string kind) {
      InEditor(kind, "milk", (window, editor) => {
        Assert.False(editor.CanUndo);
        RawKeys.Press(editor.InputElement, Key.Z, ModifierKeys.Control);
        Assert.Equal("milk", editor.Text);
      });
    }

    // A text another PC sent replaces the text in one go, and Ctrl+Z goes back to what was shown before it.
    [Theory]
    [MemberData(nameof(EditorKinds.Note), MemberType = typeof(EditorKinds))]
    public void Ctrl_z_after_a_text_from_another_pc_goes_back_to_the_text_before_it(string kind) {
      InEditor(kind, "milk", (window, editor) => {
        editor.Select(4, 0);
        RawKeys.Type(editor.InputElement, " and eggs");
        window.SaveNoteNow();
        Assert.True(window.TakeSyncedText("from work"));
        WpfAppHost.Pump();
        Assert.True(editor.CanUndo);
        RawKeys.Press(editor.InputElement, Key.Z, ModifierKeys.Control);
        Assert.Equal("milk and eggs", editor.Text);
      });
    }

    // ---- Clicks and drags ----

    [Theory]
    [MemberData(nameof(EditorKinds.Note), MemberType = typeof(EditorKinds))]
    public void A_drag_from_the_right_padding_selects_backwards(string kind) {
      InEditor(kind, Text, (window, editor) => {
        Rect to = At(editor, 8);
        RawMouse.Drag(editor.Element, new Point(editor.Element.ActualWidth - 6, MidY(editor, Line2 + 3)), new Point(to.X + 1, to.Y + to.Height / 2));
        Assert.Equal(8, editor.SelectionStart);
        Assert.Equal(Line3 - 2 - 8, editor.SelectionLength);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Note), MemberType = typeof(EditorKinds))]
    public void A_drag_from_the_padding_below_the_text_area_scrolls_the_text(string kind) {
      string lines = string.Join("\r\n", Enumerable.Range(1, 80).Select(i => "Line number " + i));
      InEditor(kind, lines, (window, editor) => {
        editor.ScrollToHome();
        editor.Select(0, 0);
        WpfAppHost.Pump();
        RawMouse.Drag(editor.Element, new Point(6, MidY(editor, 0)), new Point(6, editor.Element.ActualHeight - 4));
        Assert.True(editor.VerticalOffset > 0, "Scrolled: " + editor.VerticalOffset);
        Assert.Equal(0, editor.SelectionStart);
        Assert.True(editor.SelectionLength > 100, "Selected: " + editor.SelectionLength);
      });
    }

    [Theory]
    [InlineData("note", 2, "words")]
    [InlineData("note", 3, null)]
    public void Two_clicks_on_a_wrapped_row_select_a_word_and_three_the_whole_paragraph(string kind, int clicks, string selected) {
      string paragraph = string.Concat(Enumerable.Repeat("plenty of words ", 40)).TrimEnd();
      InEditor(kind, paragraph + "\r\nend", (window, editor) => {
        Wrap(window);
        Assert.True(editor.LineCount > 3, "Wrapped: " + editor.LineCount);
        int word = paragraph.IndexOf("words", editor.GetCharacterIndexFromLineIndex(1), StringComparison.Ordinal);
        Rect at = At(editor, word + 2);
        RawMouse.Clicks(editor.Element, new Point(at.X + 1, at.Y + at.Height / 2), clicks, Pace);
        Assert.Equal(selected ?? paragraph, editor.SelectedText);
      });
    }

    private static void Wrap(TextEditWindow window) {
      Button wrap = LiveHighlightTests.Named<Button>(window, "ButtonWrap");
      wrap.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, wrap));
      WpfAppHost.Pump();
      Assert.True(window.IsWrapText);
    }

    // ---- Wrapped lines ----

    [Theory]
    [MemberData(nameof(EditorKinds.Note), MemberType = typeof(EditorKinds))]
    public void A_selection_over_a_wrapped_row_is_one_run_of_text_and_a_match_across_rows_is_shaded_on_both(string kind) {
      string paragraph = string.Concat(Enumerable.Repeat("plenty of words ", 40)).TrimEnd();
      InEditor(kind, paragraph, (window, editor) => {
        Wrap(window);
        int row1 = editor.GetCharacterIndexFromLineIndex(1);
        editor.Select(row1 - 6, 12);
        WpfAppHost.Pump();
        // No line break is added where the text wraps.
        Assert.Equal(paragraph.Substring(row1 - 6, 12), editor.SelectedText);
        Assert.NotEmpty(window.LiveMatches);
        // A match across the first wrap draws a shape on each of its two rows.
        string across = paragraph.Substring(row1 - 6, 12);
        int again = paragraph.IndexOf(across, row1 + 12, StringComparison.Ordinal);
        editor.Select(again, across.Length);
        WpfAppHost.Pump();
        Canvas layer = LiveHighlightTests.Named<Canvas>(window, "HighlightLayer");
        double firstRow = editor.Element.TranslatePoint(At(editor, row1 - 6).TopLeft, layer).Y;
        double secondRow = editor.Element.TranslatePoint(At(editor, row1 + 1).TopLeft, layer).Y;
        double[] tops = LiveHighlightTests.LiveShapes(window).Select(Canvas.GetTop).ToArray();
        Assert.Contains(tops, t => Math.Abs(t - firstRow) < 1);
        Assert.Contains(tops, t => Math.Abs(t - secondRow) < 1);
      });
    }

    // ---- Saving ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_esc_key_closes_the_window_and_saves_the_typing(string kind) {
      InEditor(kind, "milk", (window, editor) => {
        editor.Select(4, 0);
        RawKeys.Type(editor.InputElement, " and eggs");
        RawKeys.Press(editor.InputElement, Key.Escape);
        Assert.False(window.IsVisible);
        Assert.Equal("milk and eggs", Saved(window));
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Closing_the_window_saves_what_was_typed(string kind) {
      InEditor(kind, "milk", (window, editor) => {
        editor.Select(0, 0);
        RawKeys.Type(editor.InputElement, "oat ");
        window.Close();
        WpfAppHost.Pump();
        Assert.Equal("oat milk", Saved(window));
      });
    }

    // ---- Pasting ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Pasted_text_keeps_its_tabs_and_line_ends(string kind) {
      InEditor(kind, "ab", (window, editor) => {
        editor.Select(1, 0);
        RawPaste.Text(editor, "\tone\ttwo\r\n\tthree");
        Assert.Equal("a\tone\ttwo\r\n\tthreeb", editor.Text);
      });
    }

    // ---- Text size ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void A_new_text_size_or_font_keeps_the_caret_and_the_selection(string kind) {
      InEditor(kind, Text, (window, editor) => {
        editor.Select(Line2 + 5, 5);
        WpfAppHost.Pump();
        double height = At(editor, Line2 + 5).Height;
        window.PickSize(28);
        WpfAppHost.Pump();
        Assert.Equal((Line2 + 5, 5), (editor.SelectionStart, editor.SelectionLength));
        Assert.True(At(editor, Line2 + 5).Height > height * 1.5);
        window.PickFont("Consolas");
        WpfAppHost.Pump();
        Assert.Equal((Line2 + 5, 5), (editor.SelectionStart, editor.SelectionLength));
        editor.Select(Line3 + 2, 0);
        Func<ModifierKeys> old = TextEditWindow.KeyboardModifiers;
        TextEditWindow.KeyboardModifiers = () => ModifierKeys.Control;
        try {
          editor.InputElement.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
          WpfAppHost.Pump();
        } finally {
          TextEditWindow.KeyboardModifiers = old;
        }
        Assert.Equal(36.0 * 96 / 72, editor.FontSize, 3);
        Assert.Equal((Line3 + 2, 0), (editor.CaretIndex, editor.SelectionLength));
      });
    }
  }
}
