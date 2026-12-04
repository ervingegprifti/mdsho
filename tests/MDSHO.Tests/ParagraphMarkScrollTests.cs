using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using MDSHO.Editors;
using MDSHO.Helpers;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>With paragraph marks on, a note scrolls far enough that the marks at the far right and the bottom show in full.</summary>
  public class ParagraphMarkScrollTests {

    // The longest line is not the last, so it ends with ¶; the last line ends with a tab and a space.
    private static readonly string Long = string.Join("\r\n",
      Enumerable.Range(1, 60).Select(i => "Line " + i)
        .Concat(new[] { "The longest line of this note goes on and on, far past the right edge of its window, to the very end.", "last\t " }));

    private static void InNote(Action<TextEditWindow, INoteEditor> check) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => check(window, window.Editor));
      });
    }

    private static void ClickMarks(TextEditWindow window) {
      Button button = LiveHighlightTests.Named<Button>(window, "ButtonMarks");
      button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
      WpfAppHost.Pump();
    }

    // To the very end and as far right as it goes, as dragging both scroll bars does. The sideways bar may only appear
    // once the longest line shows at the end, so this takes more than one step.
    private static void ScrollFarRightAndDown(INoteEditor editor) {
      TextEditor box = (TextEditor)editor.Element;
      editor.ScrollToEnd();
      WpfAppHost.Pump();
      for (int i = 0; i < 3; i++) {
        editor.ScrollToVerticalOffset(box.ExtentHeight - box.ViewportHeight);
        WpfAppHost.Pump();
        editor.ScrollToHorizontalOffset(box.ExtentWidth - box.ViewportWidth);
        WpfAppHost.Pump();
      }
      Assert.Equal(box.ExtentHeight - box.ViewportHeight, box.VerticalOffset, 3);
      Assert.Equal(box.ExtentWidth - box.ViewportWidth, box.HorizontalOffset, 3);
    }

    private static Size SizeOf(INoteEditor editor, string mark) {
      FormattedText t = new FormattedText(mark, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, editor.Typeface,
        editor.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(editor.Element).PixelsPerDip);
      return new Size(t.WidthIncludingTrailingWhitespace, t.Height);
    }

    private static Size Extent(INoteEditor editor) {
      TextEditor box = (TextEditor)editor.Element;
      return new Size(box.ExtentWidth, box.ExtentHeight);
    }

    [Theory]
    [InlineData("Courier New", 14)]
    [InlineData("Segoe UI", 14)]
    [InlineData("Consolas", 32)]
    public void The_mark_after_the_longest_line_and_the_marks_of_the_last_line_show_in_full(string font, double size) {
      InNote((window, editor) => {
        editor.FontFamily = new FontFamily(font);
        editor.FontSize = size;
        editor.WrapText = false;
        editor.Text = Long;
        WpfAppHost.Pump();
        ClickMarks(window);
        ScrollFarRightAndDown(editor);
        Canvas layer = LiveHighlightTests.Named<Canvas>(window, "MarkLayer");
        Rect shown = editor.TextAreaIn(layer);
        int longEnd = editor.Text.LastIndexOf("\r\n", StringComparison.Ordinal);
        ParagraphMark end = window.ParagraphMarks.Single(m => m.Index == longEnd);
        Assert.Equal("¶", end.Mark);
        double right = end.At.X + SizeOf(editor, end.Mark).Width;
        Assert.True(right <= shown.Right + 0.5, $"¶ ends at {right}, the text area at {shown.Right}");
        ParagraphMark[] last = window.ParagraphMarks.Where(m => m.Index > longEnd + 1).ToArray();
        Assert.NotEmpty(last);
        Assert.All(last, m => {
          double bottom = m.At.Y + SizeOf(editor, m.Mark).Height;
          Assert.True(bottom <= shown.Bottom + 0.5, $"{m.Mark} ends at {bottom}, the text area at {shown.Bottom}");
        });
      });
    }

    [Fact]
    public void The_scroll_size_grows_only_while_marks_show_and_only_sideways() {
      InNote((window, editor) => {
        editor.WrapText = false;
        editor.Text = Long;
        ScrollFarRightAndDown(editor);
        Size off = Extent(editor);
        double left = editor.HorizontalOffset;
        Rect caret = editor.GetRectFromCharacterIndex(editor.Text.Length);
        ClickMarks(window);
        Assert.True(Extent(editor).Width > off.Width, $"{off.Width} -> {Extent(editor).Width}");
        Assert.Equal(off.Height, Extent(editor).Height, 3);
        // The text stays where it was.
        Assert.Equal(left, editor.HorizontalOffset, 3);
        Assert.Equal(caret, editor.GetRectFromCharacterIndex(editor.Text.Length));
        // The far right stays put when the view is laid out again.
        ScrollFarRightAndDown(editor);
        double far = editor.HorizontalOffset;
        Assert.True(far > left, $"{left} -> {far}");
        ((TextEditor)editor.Element).TextArea.TextView.Redraw();
        WpfAppHost.Pump();
        Assert.Equal(far, editor.HorizontalOffset, 3);
        ClickMarks(window);
        Assert.Equal(off.Width, Extent(editor).Width, 3);
        Assert.Equal(off.Height, Extent(editor).Height, 3);
        Assert.Equal(left, editor.HorizontalOffset, 3);
      });
    }

    [Fact]
    public void With_Wrap_text_on_the_marks_leave_the_scroll_size_as_it_is() {
      InNote((window, editor) => {
        editor.WrapText = true;
        editor.Text = Long;
        WpfAppHost.Pump();
        Size off = Extent(editor);
        ClickMarks(window);
        Assert.Equal(off, Extent(editor));
      });
    }
  }
}
