using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The block (vertical) selection of a note: Alt+drag and Alt+Shift+arrow keys select the same columns of several
  /// lines, and typing, Delete and Backspace change every one of them. Only with Wrap text off.
  /// </summary>
  public class NoteBlockSelectionTests {
    // Columns are places in the line. The second line is short, the fourth empty.
    private const string Text = "one 11 red\r\ntwo\r\nthree 33 blue\r\n\r\nfour 444 pink";

    internal static void InNote(string text, Action<TextEditWindow, AvalonNoteEditor> check, string font = "Consolas") {
      NoteImageEditorTests.InNote(() => text, (window, editor) => {
        editor.WrapText = false;
        editor.FontFamily = new FontFamily(font);
        WpfAppHost.Pump();
        check(window, editor);
      });
    }

    private static double Letter(INoteEditor editor) {
      int first = editor.GetCharacterIndexFromLineIndex(0);
      return editor.GetRectFromCharacterIndex(first + 1).X - editor.GetRectFromCharacterIndex(first).X;
    }

    // The point at a column of a line, also past its end (in letters of the fixed-width font).
    internal static Point At(INoteEditor editor, int line, double column) {
      Rect start = editor.GetRectFromCharacterIndex(editor.GetCharacterIndexFromLineIndex(line));
      return new Point(start.X + column * Letter(editor), start.Y + start.Height / 2);
    }

    internal static void AltDrag(AvalonNoteEditor editor, int line, double column, int toLine, double toColumn, bool shift = false) {
      Point from = At(editor, line, column), to = At(editor, toLine, toColumn);
      RawMouse.WithKeys(true, shift, () => RawMouse.Drag(editor.Element, from, to));
    }

    private static void Keys(AvalonNoteEditor editor, params Key[] keys) {
      foreach (Key key in keys) {
        RawKeys.PressWithAlt(editor.InputElement, key, shift: true);
      }
    }

    private static void Type(AvalonNoteEditor editor, string text) {
      foreach (char c in text) {
        RawKeys.Type(editor.InputElement, c.ToString());
      }
    }

    private static void Undo(AvalonNoteEditor editor) => RawKeys.Press(editor.InputElement, Key.Z, ModifierKeys.Control);

    // ---- Selecting ----

    [Theory]
    [InlineData(0, 4, 2, 8)]
    [InlineData(2, 8, 0, 4)]
    [InlineData(0, 8, 2, 4)]
    [InlineData(2, 4, 0, 8)]
    public void Alt_and_a_drag_select_a_block_in_any_direction(int line, int column, int toLine, int toColumn) {
      InNote(Text, (window, editor) => {
        AltDrag(editor, line, column, toLine, toColumn);
        Assert.Equal(3, editor.BlockRows);
        Assert.Equal("11 r\r\n\r\ne 33", editor.SelectedText);
        Assert.Equal(4, editor.SelectionStart);
        Assert.Equal("one 11 red\r\ntwo\r\nthree 33".Length - 4, editor.SelectionLength);
        Assert.Equal(Text, editor.Text);
      });
    }

    [Fact]
    public void A_block_can_start_right_of_a_short_line() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 1, 8, 2, 12);
        Assert.Equal(2, editor.BlockRows);
        Assert.Equal("\r\n blu", editor.SelectedText);
      });
    }

    [Fact]
    public void Alt_and_a_drag_in_one_line_select_as_a_normal_drag() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 0, 4, 0, 6);
        Assert.Equal("11", editor.SelectedText);
        Assert.Equal((4, 2), (editor.SelectionStart, editor.SelectionLength));
      });
    }

    [Fact]
    public void Alt_shift_and_arrow_keys_select_a_block() {
      InNote(Text, (window, editor) => {
        editor.Select(4, 0);
        Keys(editor, Key.Right, Key.Right, Key.Down, Key.Down);
        Assert.Equal(3, editor.BlockRows);
        Assert.Equal("11\r\n\r\ne ", editor.SelectedText);
        Keys(editor, Key.Up, Key.Up, Key.Left);
        Assert.Equal(0, editor.BlockRows);
        Assert.Equal("1", editor.SelectedText);
        Keys(editor, Key.Left, Key.Left, Key.Left, Key.Down);
        Assert.Equal("e \r\no", editor.SelectedText);
      });
    }

    [Fact]
    public void Alt_shift_and_right_go_on_past_the_end_of_a_line() {
      InNote("ab\r\nabcdef", (window, editor) => {
        editor.Select(1, 0);
        Keys(editor, Key.Right, Key.Right, Key.Right, Key.Down);
        Assert.Equal("b\r\nbcd", editor.SelectedText);
      });
    }

    [Fact]
    public void Alt_shift_home_end_and_page_keys_move_the_end_of_the_block() {
      InNote("abc\r\nabcdef\r\nx", (window, editor) => {
        editor.Select(2, 0);
        Keys(editor, Key.Down, Key.End);
        Assert.Equal("c\r\ncdef", editor.SelectedText);
        Keys(editor, Key.Home);
        Assert.Equal("ab\r\nab", editor.SelectedText);
        Keys(editor, Key.PageDown);
        Assert.Equal("ab\r\nab\r\nx", editor.SelectedText);
        Keys(editor, Key.PageUp);
        Assert.Equal("ab", editor.SelectedText);
      });
    }

    [Fact]
    public void Alt_shift_and_a_down_key_go_on_from_a_normal_selection() {
      InNote("abcdef\r\nabcdef", (window, editor) => {
        editor.Select(1, 0);
        RawKeys.Press(editor.InputElement, Key.Right, ModifierKeys.Shift);
        RawKeys.Press(editor.InputElement, Key.Right, ModifierKeys.Shift);
        Keys(editor, Key.Down);
        Assert.Equal("bc\r\nbc", editor.SelectedText);
      });
    }

    [Fact]
    public void Alt_shift_and_a_click_select_a_block_from_the_caret() {
      InNote(Text, (window, editor) => {
        editor.Select(4, 0);
        AltDrag(editor, 2, 6, 2, 6, shift: true);
        Assert.Equal("11\r\n\r\ne ", editor.SelectedText);
      });
    }

    [Fact]
    public void A_plain_click_ends_the_block() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 0, 4, 2, 8);
        RawMouse.Clicks(editor.Element, At(editor, 0, 5), 1, 0);
        Assert.Equal(0, editor.BlockRows);
        Assert.Equal((5, 0), (editor.CaretIndex, editor.SelectionLength));
      });
    }

    [Fact]
    public void An_arrow_key_ends_the_block_where_it_ended() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 0, 4, 2, 8);
        RawKeys.Press(editor.InputElement, Key.Right);
        Assert.Equal(0, editor.BlockRows);
        Assert.Equal(("one 11 red\r\ntwo\r\nthree 33".Length, 0), (editor.CaretIndex, editor.SelectionLength));
        AltDrag(editor, 0, 4, 2, 8);
        RawKeys.Press(editor.InputElement, Key.Up);
        Assert.Equal((0, "one 11 red\r\ntwo".Length), (editor.BlockRows, editor.CaretIndex));
      });
    }

    [Fact]
    public void Esc_ends_the_block_and_only_the_next_one_closes_the_note() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 0, 4, 2, 8);
        RawKeys.Press(editor.InputElement, Key.Escape);
        Assert.True(window.IsVisible);
        Assert.Equal((0, 0), (editor.BlockRows, editor.SelectionLength));
        RawKeys.Press(editor.InputElement, Key.Escape);
        Assert.False(window.IsVisible);
      });
    }

    [Fact]
    public void Letting_go_of_alt_after_a_block_opens_no_menu() {
      InNote(Text, (window, editor) => {
        editor.Focus();
        Assert.False(RawKeys.ReleaseAlt(editor.InputElement));
        AltDrag(editor, 0, 4, 2, 8);
        Assert.True(RawKeys.ReleaseAlt(editor.InputElement));
        Assert.True(editor.IsKeyboardFocused);
        Assert.Equal(3, editor.BlockRows);
        // Only that one.
        Assert.False(RawKeys.ReleaseAlt(editor.InputElement));
      });
    }

    [Fact]
    public void A_drag_past_the_edge_scrolls_and_goes_on_selecting() {
      string lines = string.Join("\r\n", Enumerable.Range(100, 80).Select(i => i + " line"));
      InNote(lines, (window, editor) => {
        editor.ScrollToHome();
        editor.Select(0, 0);
        WpfAppHost.Pump();
        Point from = At(editor, 0, 0), to = new Point(At(editor, 0, 3).X, editor.Element.ActualHeight - 4);
        RawMouse.WithKeys(true, false, () => RawMouse.Drag(editor.Element, from, to));
        Assert.True(editor.VerticalOffset > 0, "Scrolled: " + editor.VerticalOffset);
        Assert.True(editor.BlockRows > 10, "Lines: " + editor.BlockRows);
        Assert.Equal(string.Join("\r\n", Enumerable.Range(100, editor.BlockRows)), editor.SelectedText);
      });
    }

    [Fact]
    public void The_keys_bring_the_end_of_the_block_into_view() {
      string lines = string.Join("\r\n", Enumerable.Range(100, 80).Select(i => i + " line"));
      InNote(lines, (window, editor) => {
        editor.Select(0, 0);
        Keys(editor, Enumerable.Repeat(Key.Down, 60).ToArray());
        Assert.Equal(61, editor.BlockRows);
        Assert.InRange(60, editor.GetFirstVisibleLineIndex(), editor.GetLastVisibleLineIndex());
      });
    }

    // ---- Typing and deleting ----

    [Fact]
    public void Typing_over_a_block_goes_on_every_line_and_one_undo_takes_it_back() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 0, 4, 2, 6);
        Type(editor, "xyz");
        Assert.Equal("one xyz red\r\ntwo xyz\r\nthrexyz33 blue\r\n\r\nfour 444 pink", editor.Text);
        Undo(editor);
        Assert.Equal(Text, editor.Text);
        // The block is there again, as it was.
        Assert.Equal("11\r\n\r\ne ", editor.SelectedText);
        RawKeys.Press(editor.InputElement, Key.Y, ModifierKeys.Control);
        Assert.Equal("one xyz red\r\ntwo xyz\r\nthrexyz33 blue\r\n\r\nfour 444 pink", editor.Text);
      });
    }

    [Fact]
    public void A_block_of_no_width_types_on_every_line() {
      InNote("a\r\nb\r\nc", (window, editor) => {
        editor.Select(0, 0);
        Keys(editor, Key.Down, Key.Down);
        Assert.Equal(3, editor.BlockRows);
        Assert.Equal("", editor.SelectedText);
        Type(editor, "- ");
        Assert.Equal("- a\r\n- b\r\n- c", editor.Text);
        RawKeys.Press(editor.InputElement, Key.Tab);
        Assert.Equal("- \ta\r\n- \tb\r\n- \tc", editor.Text);
      });
    }

    [Fact]
    public void Delete_and_backspace_take_out_the_block() {
      foreach (Key key in new[] { Key.Delete, Key.Back }) {
        InNote(Text, (window, editor) => {
          AltDrag(editor, 0, 4, 2, 6);
          RawKeys.Press(editor.InputElement, key);
          Assert.Equal("one  red\r\ntwo\r\nthre33 blue\r\n\r\nfour 444 pink", editor.Text);
          Undo(editor);
          Assert.Equal(Text, editor.Text);
        });
      }
    }

    [Fact]
    public void Delete_and_backspace_with_a_block_of_no_width_take_one_letter_of_every_line_and_never_join_lines() {
      InNote("abc\r\nabc\r\na", (window, editor) => {
        editor.Select(1, 0);
        Keys(editor, Key.Down, Key.Down);
        RawKeys.Press(editor.InputElement, Key.Delete);
        Assert.Equal("ac\r\nac\r\na", editor.Text);
        RawKeys.Press(editor.InputElement, Key.Back);
        Assert.Equal("c\r\nc\r\n", editor.Text);
        RawKeys.Press(editor.InputElement, Key.Back);
        Assert.Equal("c\r\nc\r\n", editor.Text);
        Undo(editor);
        Undo(editor);
        Assert.Equal("abc\r\nabc\r\na", editor.Text);
      });
    }

    [Fact]
    public void Backspace_right_of_a_short_line_goes_back_without_taking_its_letters() {
      InNote("abcdef\r\nab\r\nabcdef", (window, editor) => {
        editor.Select(5, 0);
        Keys(editor, Key.Down, Key.Down);
        RawKeys.Press(editor.InputElement, Key.Back);
        Assert.Equal("abcdf\r\nab\r\nabcdf", editor.Text);
        Type(editor, "X");
        Assert.Equal("abcdXf\r\nab  X\r\nabcdXf", editor.Text);
      });
    }

    [Fact]
    public void Ctrl_backspace_and_ctrl_delete_take_a_word_of_every_line() {
      InNote("say one two\r\nsay six ten", (window, editor) => {
        editor.Select(4, 0);
        Keys(editor, Key.Down);
        RawKeys.Press(editor.InputElement, Key.Delete, ModifierKeys.Control);
        Assert.Equal("say two\r\nsay ten", editor.Text);
        RawKeys.Press(editor.InputElement, Key.Back, ModifierKeys.Control);
        Assert.Equal("two\r\nten", editor.Text);
        RawKeys.Press(editor.InputElement, Key.Back, ModifierKeys.Control);
        Assert.Equal("two\r\nten", editor.Text);
      });
    }

    [Fact]
    public void Enter_ends_the_block_and_starts_one_new_line_at_the_cursor() {
      InNote("abcd\r\nabcd", (window, editor) => {
        AltDrag(editor, 0, 1, 1, 3);
        RawKeys.Press(editor.InputElement, Key.Enter);
        Assert.Equal("abcd\r\nabc\r\nd", editor.Text);
        Assert.Equal(0, editor.BlockRows);
      });
    }

    // In a font with narrow and wide letters the columns don't line up: each line keeps its own place.
    [Fact]
    public void Letters_typed_in_a_font_of_uneven_widths_stay_together_on_every_line() {
      InNote("iiiiiiiiii\r\nWWWWWW\r\nabc", (window, editor) => {
        editor.Select(6, 0);
        Keys(editor, Key.Down, Key.Down);
        Type(editor, "Will");
        Assert.All(editor.Text.Split("\r\n"), line => Assert.Contains("Will", line));
        RawKeys.Press(editor.InputElement, Key.Back);
        RawKeys.Press(editor.InputElement, Key.Back);
        Assert.All(editor.Text.Split("\r\n"), line => Assert.Contains("Wi", line));
        Assert.DoesNotContain("Wil", editor.Text);
      }, "Segoe UI");
    }

    [Fact]
    public void In_a_font_of_uneven_widths_the_block_takes_the_letters_between_its_sides() {
      InNote("iiiiiiiiiiiiiiiiiiii\r\nWWWWWW", (window, editor) => {
        Point from = At(editor, 1, 0);
        Rect right = editor.GetRectFromCharacterIndex("iiiiiiiiiiiiiiiiiiii\r\n".Length + 2);
        Rect top = editor.GetRectFromCharacterIndex(0);
        RawMouse.WithKeys(true, false, () => RawMouse.Drag(editor.Element, from, new Point(right.X, top.Y + top.Height / 2)));
        string[] rows = editor.SelectedText.Split("\r\n");
        Assert.Equal("WW", rows[1]);
        Assert.InRange(rows[0].Length, 4, 12);
      }, "Segoe UI");
    }

    // ---- Wrap text ----

    [Fact]
    public void With_wrap_text_on_alt_changes_nothing() {
      InNote(Text, (window, editor) => {
        editor.WrapText = true;
        WpfAppHost.Pump();
        // From the padding: a drag that starts on the text asks Windows where the real mouse is.
        RawMouse.WithKeys(true, false, () => RawMouse.Drag(editor.Element, new Point(6, At(editor, 0, 0).Y), At(editor, 2, 6)));
        Assert.Equal(0, editor.BlockRows);
        Assert.Equal("one 11 red\r\ntwo\r\nthree ", editor.SelectedText);
        editor.Select(4, 0);
        Keys(editor, Key.Right, Key.Right);
        Assert.Equal((0, "11"), (editor.BlockRows, editor.SelectedText));
      });
    }

    [Fact]
    public void Turning_wrap_text_on_ends_the_block() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 0, 4, 2, 6);
        editor.WrapText = true;
        WpfAppHost.Pump();
        Assert.Equal((0, 0), (editor.BlockRows, editor.SelectionLength));
        Type(editor, "x");
        Assert.Equal("one 11 red\r\ntwo\r\nthree x33 blue\r\n\r\nfour 444 pink", editor.Text);
      });
    }

    [Fact]
    public void An_undo_after_wrap_text_is_turned_on_brings_no_block_back() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 0, 4, 2, 6);
        Type(editor, "x");
        editor.WrapText = true;
        WpfAppHost.Pump();
        Undo(editor);
        Assert.Equal(Text, editor.Text);
        Assert.Equal(0, editor.BlockRows);
      });
    }

    // ---- Pictures and redacted words ----

    [Fact]
    public void A_picture_is_wholly_in_the_block_or_wholly_out() {
      string token = null;
      NoteImageEditorTests.InNote(() => "ab" + (token = NoteImageEditorTests.Image(80, 20)) + "cd\r\n12345678901234567890", (window, editor) => {
        editor.WrapText = false;
        editor.FontFamily = new FontFamily("Consolas");
        WpfAppHost.Pump();
        Rect before = editor.GetRectFromCharacterIndex(2), after = editor.GetRectFromCharacterIndex(2 + token.Length);
        int line2 = editor.Text.IndexOf("123", StringComparison.Ordinal);
        Rect below = editor.GetRectFromCharacterIndex(line2);
        double width = after.X - before.X;
        foreach ((double part, bool whole) in new[] { (0.3, false), (0.8, true) }) {
          RawMouse.WithKeys(true, false, () => RawMouse.Drag(editor.Element,
            new Point(below.X, below.Y + below.Height / 2), new Point(before.X + width * part, before.Y + before.Height / 2)));
          Assert.Equal(2, editor.BlockRows);
          Assert.Equal(whole ? "ab" + token : "ab", editor.SelectedText.Split("\r\n")[0]);
        }
        RawKeys.Press(editor.InputElement, Key.Delete);
        Assert.StartsWith("cd\r\n", editor.Text);
      });
    }

    [Fact]
    public void Backspace_in_a_block_of_no_width_takes_a_whole_picture() {
      string token = null;
      NoteImageEditorTests.InNote(() => "a\r\n" + (token = NoteImageEditorTests.Image(8, 8)), (window, editor) => {
        editor.WrapText = false;
        WpfAppHost.Pump();
        editor.Select(1, 0);
        Keys(editor, Key.Down);
        RawKeys.Press(editor.InputElement, Key.Back);
        Assert.Equal("\r\n", editor.Text);
      });
    }

    [Fact]
    public void A_block_through_a_covered_word_never_shows_it() {
      RedactionBarTests.InNote("say Falcon now\r\nsay 1234567890 now", "Falcon", (window, editor) => {
        editor.WrapText = false;
        editor.FontFamily = new FontFamily("Consolas");
        WpfAppHost.Pump();
        for (int column = 5; column < 13; column++) {
          AltDrag(editor, 1, 0, 0, column);
          Assert.Equal(2, editor.BlockRows);
          string first = editor.SelectedText.Split("\r\n")[0];
          Assert.True(first == "say " || first.StartsWith("say Falcon", StringComparison.Ordinal), first);
          Assert.StartsWith("say ▬ now\n", RedactionBarTests.Drawn(editor));
          Assert.Equal(first != "say ", RedactionBarTests.Bars(editor).Single().IsSelected);
        }
      });
    }

    // ---- How it looks ----

    private static uint[] Picture(AvalonNoteEditor editor, params Point[] at) {
      FrameworkElement element = editor.Element;
      RenderTargetBitmap picture = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
      picture.Render(element);
      return at.Select(p => {
        uint[] pixel = new uint[1];
        picture.CopyPixels(new Int32Rect((int)p.X, (int)p.Y, 1, 1), pixel, 4, 0);
        return pixel[0];
      }).ToArray();
    }

    [Theory]
    [InlineData("White", "Black")]
    [InlineData("#202020", "White")]
    public void The_block_has_the_colour_of_a_normal_selection_also_where_a_line_is_short(string back, string fore) {
      InNote("a          b\r\nab\r\n\r\na          b", (window, editor) => {
        Brush Of(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        editor.SetBackground(Of(back));
        ((Control)editor.Element).Foreground = Of(fore);
        editor.Focus();
        editor.Select(0, 8);
        WpfAppHost.Pump();
        Point gap = At(editor, 0, 5.5), outside = At(editor, 0, 9.5);
        uint[] normal = Picture(editor, gap, outside);
        Assert.NotEqual(normal[0], normal[1]);
        AltDrag(editor, 0, 3, 3, 8);
        editor.Focus();
        WpfAppHost.Pump();
        Assert.Equal(4, editor.BlockRows);
        uint[] block = Picture(editor, gap, At(editor, 1, 5.5), At(editor, 2, 5.5), At(editor, 3, 5.5));
        Assert.All(block, p => Assert.Equal(normal[0], p));
        uint[] around = Picture(editor, At(editor, 1, 9.5), At(editor, 2, 2.3), At(editor, 2, 9.5), outside);
        Assert.All(around, p => Assert.Equal(normal[1], p));
      });
    }

    [Fact]
    public void A_block_of_no_width_shows_a_line_on_every_row() {
      InNote("abcdef\r\nab\r\nabcdef", (window, editor) => {
        editor.Focus();
        editor.Select(4, 0);
        Keys(editor, Key.Down, Key.Down);
        WpfAppHost.Pump();
        double x = Math.Round(At(editor, 1, 4).X);
        // The short line has nothing else there.
        uint[] pixels = Picture(editor, Enumerable.Range(-1, 3).Select(i => new Point(x + i, At(editor, 1, 0).Y)).ToArray());
        Assert.True(pixels.Distinct().Count() > 1);
        Assert.Equal(3, editor.BlockRows);
      });
    }

    // ---- The rest of the window ----

    [Fact]
    public void Ctrl_d_puts_the_block_again_right_of_it() {
      InNote("ab1\r\nab\r\nab3x", (window, editor) => {
        AltDrag(editor, 0, 0, 2, 3);
        RawKeys.Press(editor.InputElement, Key.D, ModifierKeys.Control);
        Assert.Equal("ab1ab1\r\nab ab\r\nab3ab3x", editor.Text);
        Assert.Equal("ab1\r\nab\r\nab3", editor.SelectedText);
        Assert.Equal(3, editor.SelectionStart);
        Undo(editor);
        Assert.Equal("ab1\r\nab\r\nab3x", editor.Text);
      });
    }

    [Fact]
    public void Ctrl_d_with_a_block_of_no_width_duplicates_the_line_of_the_cursor() {
      InNote("ab\r\ncd", (window, editor) => {
        editor.Select(1, 0);
        Keys(editor, Key.Down);
        RawKeys.Press(editor.InputElement, Key.D, ModifierKeys.Control);
        Assert.Equal("ab\r\ncd\r\ncd", editor.Text);
      });
    }

    [Fact]
    public void Redact_selected_text_covers_what_the_block_has_on_each_line() {
      InNote("id Anna x\r\nid Omar x\r\nend", (window, editor) => {
        AltDrag(editor, 0, 3, 1, 7);
        Assert.True(((MenuItem)window.BuildTextMenu().Items.OfType<FrameworkElement>().Single(i => (string)i.Tag == "Redact")).IsEnabled);
        window.RedactSelection();
        WpfAppHost.Pump();
        Assert.Equal(new[] { "Anna", "Omar" }, window.Shortcut.RedactedWords);
        Assert.StartsWith("id ▬ x\nid ▬ x\n", RedactionBarTests.Drawn(editor));
        Assert.Equal("Anna\r\nOmar", editor.SelectedText);
      });
    }

    // A highlight is one piece of text: the lines of a block together are not in the note as such.
    [Fact]
    public void A_block_over_several_lines_highlights_nothing() {
      InNote("ab cd\r\nab cd\r\nab\r\nab", (window, editor) => {
        AltDrag(editor, 0, 0, 1, 2);
        WpfAppHost.Pump();
        Assert.Equal("ab\r\nab", editor.SelectedText);
        Assert.Empty(window.LiveMatches);
        Assert.Empty(LiveHighlightTests.LiveShapes(window));
        StackPanel row = (StackPanel)window.BuildTextMenu().Items.OfType<MenuItem>().Single(i => (string)i.Tag == "HighlightRow").Header;
        Assert.All(row.Children.OfType<Button>(), b => Assert.False(b.IsEnabled));
        window.PickHighlight(HighlightColors.All[0]);
        Assert.Equal("", window.Shortcut.NoteHighlights ?? "");
      });
    }

    [Fact]
    public void A_right_click_in_the_block_keeps_it_and_one_beside_it_ends_it() {
      InNote(Text, (window, editor) => {
        void Right(int line, double column) {
          window.ContextMenuOpening += (s, e) => e.Handled = true;
          editor.Element.ContextMenuOpening += (s, e) => e.Handled = true;
          RawMouse.Right(editor.Element, At(editor, line, column));
        }
        AltDrag(editor, 0, 4, 2, 8);
        Right(1, 6);
        Assert.Equal(3, editor.BlockRows);
        // Between the first and the last selected letter, but not in the block.
        Right(0, 9);
        Assert.Equal((0, 9), (editor.BlockRows, editor.CaretIndex));
      });
    }

    [Fact]
    public void A_text_from_another_pc_ends_the_block() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 0, 4, 2, 8);
        window.SaveNoteNow();
        Assert.True(window.TakeSyncedText("new"));
        WpfAppHost.Pump();
        Assert.Equal((0, "new"), (editor.BlockRows, editor.Text));
        Type(editor, "x");
        Assert.Equal(4, editor.Text.Length);
      });
    }

    [Fact]
    public void Ctrl_a_after_a_block_selects_all_text() {
      InNote(Text, (window, editor) => {
        AltDrag(editor, 0, 4, 2, 8);
        RawKeys.Press(editor.InputElement, Key.A, ModifierKeys.Control);
        Assert.Equal((0, Text), (editor.BlockRows, editor.SelectedText));
      });
    }

    [Theory]
    [InlineData("comment")]
    [InlineData("snippet")]
    public void A_comment_and_a_snippet_have_no_block(string kind) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, kind);
        LiveHighlightTests.Shown(window, () => {
          INoteEditor editor = window.Editor;
          editor.Text = "abcdef\r\nabcdef";
          WpfAppHost.Pump();
          RawMouse.WithKeys(true, false, () => RawMouse.Drag(editor.Element, new Point(6, At(editor, 0, 0).Y), At(editor, 1, 3)));
          Assert.Equal(0, editor.BlockRows);
          Assert.Equal("abcdef\r\nabc", editor.SelectedText);
        });
      });
    }

    // Laying out thousands of lines for each step would make the keys lag.
    [Fact]
    public void A_block_over_many_lines_stays_fast() {
      InNote(string.Join("\r\n", Enumerable.Range(10000, 2000).Select(i => i + " some words in a line of a long note")), (window, editor) => {
        editor.Select(3, 0);
        Point top = At(editor, 0, 3);
        Keys(editor, Enumerable.Repeat(Key.PageDown, 30).ToArray());
        Assert.True(editor.BlockRows > 400, "Lines: " + editor.BlockRows);
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        Keys(editor, Key.Right, Key.Right, Key.Down, Key.Down, Key.Down);
        Assert.True(watch.ElapsedMilliseconds < 5 * 300, watch.ElapsedMilliseconds + " ms for 5 keys over " + editor.BlockRows + " lines");
      });
    }
  }
}
