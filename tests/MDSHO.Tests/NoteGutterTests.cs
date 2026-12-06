using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using IScrollInfo = System.Windows.Controls.Primitives.IScrollInfo;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A note keeps the vertical scroll bar's room free right of its text, shown or not, as CSS scrollbar-gutter: stable
  /// does. The text keeps one width when the bar comes or goes, and no character goes under the bar.
  /// </summary>
  public class NoteGutterTests {

    private const string Long = "The quick brown fox jumps over the lazy dog while the note window keeps its resize fixes. Th";

    private static string Note(int lines) {
      return string.Join("\r\n", Enumerable.Range(0, lines).Select(i => i == 0 ? Long + " " + Long + " " + Long : "Line " + i));
    }

    private static ScrollBar Bar(INoteEditor editor) {
      return NoteImageEditorTests.All<ScrollBar>(editor.Element).First(b => b.Orientation == System.Windows.Controls.Orientation.Vertical);
    }

    // The width the text is laid out to (wraps at, with Wrap on).
    private static double TextWidth(INoteEditor editor) {
      return ((IScrollInfo)WpfAppHost.VisualDescendants<ICSharpCode.AvalonEdit.Rendering.TextView>(editor.Element).First()).ViewportWidth;
    }

    // Where each row of the first line starts, and the right edge of its rightmost character.
    private static (int[] Rows, double Right) Layout(INoteEditor editor) {
      int length = editor.GetLineLength(0);
      double right = 0;
      var rows = new System.Collections.Generic.List<int>();
      double top = double.NaN;
      for (int i = 0; i < length; i++) {
        Rect r = editor.GetRectFromCharacterIndex(i, true);
        if (r.IsEmpty) {
          continue;
        }
        if (Math.Abs(r.Top - top) > 0.5) {
          rows.Add(i);
          top = r.Top;
        }
        right = Math.Max(right, r.Right);
      }
      return (rows.ToArray(), right);
    }

    private static void InNote(int lines, Action<TextEditWindow, INoteEditor> check, bool wrap = true) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(Note(lines));
        window = TextEditWindow.ForNote(window.Shortcut);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = 100;
        window.Top = 100;
        window.Width = 420;
        window.Height = 600;
        window.Show();
        try {
          WpfAppHost.Pump();
          INoteEditor editor = window.Editor;
          editor.WrapText = wrap;
          WpfAppHost.Pump();
          check(window, editor);
        } finally {
          window.Close();
          WpfAppHost.Pump();
        }
      });
    }

    [Fact]
    public void With_wrap_on_the_bar_coming_on_a_resize_keeps_the_text_width_and_cuts_no_character() {
      InNote(12, (window, editor) => {
        Assert.False(Bar(editor).IsVisible);
        (int[] rows, double right) before = Layout(editor);
        double width = TextWidth(editor);
        window.Height = 220;
        WpfAppHost.Pump();
        ScrollBar bar = Bar(editor);
        Assert.True(bar.IsVisible);
        (int[] rows, double right) after = Layout(editor);
        double barLeft = bar.TranslatePoint(new Point(0, 0), editor.Element).X;
        Assert.True(after.right <= barLeft, $"The text reaches {after.right:0.#}, under the bar at {barLeft:0.#}.");
        Assert.Equal(before.rows, after.rows);
        Assert.Equal(width, TextWidth(editor));
        window.Height = 600;
        WpfAppHost.Pump();
        Assert.False(Bar(editor).IsVisible);
        Assert.Equal(width, TextWidth(editor));
        Assert.Equal(before.rows, Layout(editor).Rows);
      });
    }

    [Fact]
    public void With_wrap_on_the_bar_coming_as_text_is_added_keeps_the_text_width_and_cuts_no_character() {
      InNote(3, (window, editor) => {
        Assert.False(Bar(editor).IsVisible);
        (int[] rows, double right) before = Layout(editor);
        double width = TextWidth(editor);
        editor.Select(editor.Text.Length, 0);
        editor.SelectedText = string.Concat(Enumerable.Range(0, 40).Select(i => "\r\nMore " + i));
        WpfAppHost.Pump();
        ScrollBar bar = Bar(editor);
        Assert.True(bar.IsVisible);
        (int[] rows, double right) after = Layout(editor);
        double barLeft = bar.TranslatePoint(new Point(0, 0), editor.Element).X;
        Assert.True(after.right <= barLeft, $"The text reaches {after.right:0.#}, under the bar at {barLeft:0.#}.");
        Assert.Equal(before.rows, after.rows);
        Assert.Equal(width, TextWidth(editor));
      });
    }

    [Fact]
    public void With_wrap_off_the_end_of_a_long_line_can_be_scrolled_clear_of_the_bar() {
      InNote(40, (window, editor) => {
        ScrollBar bar = Assert.IsType<ScrollBar>(Bar(editor));
        Assert.True(bar.IsVisible);
        editor.Focus();
        editor.Select(editor.GetLineLength(0), 0);
        editor.ScrollToLine(0);
        WpfAppHost.Pump();
        editor.ScrollToHorizontalOffset(100000);
        WpfAppHost.Pump();
        Rect last = editor.GetRectFromCharacterIndex(editor.GetLineLength(0) - 1, true);
        double barLeft = bar.TranslatePoint(new Point(0, 0), editor.Element).X;
        Assert.True(last.Right <= barLeft, $"The line ends at {last.Right:0.#}, under the bar at {barLeft:0.#}, scrolled {editor.HorizontalOffset:0.#}.");
      }, wrap: false);
    }
  }
}
