using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// With Wrap off a note keeps its vertical bar's room free too: nothing is drawn there while the bar is hidden, so a
  /// long line is cut at the same place, bar or not; its end still scrolls into view; a click there is a padding click.
  /// </summary>
  public class NoteWrapOffGutterTests {

    private static readonly string Long = string.Concat(Enumerable.Repeat("The quick brown fox jumps over the lazy dog. ", 8)) + "Th";

    private static void InNote(Action<TextEditWindow, INoteEditor> check) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(Long + string.Concat(Enumerable.Range(2, 7).Select(i => "\r\nLine " + i)));
        window = TextEditWindow.ForNote(window.Shortcut);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = 100;
        window.Top = 100;
        window.Width = 460;
        window.Height = 450;
        window.Show();
        try {
          WpfAppHost.Pump();
          INoteEditor editor = window.Editor;
          editor.WrapText = false;
          editor.Select(editor.Text.Length, 0);
          editor.ScrollToHome();
          WpfAppHost.Pump();
          check(window, editor);
        } finally {
          window.Close();
          WpfAppHost.Pump();
        }
      });
    }

    private static ScrollBar Bar(INoteEditor editor) {
      return NoteImageEditorTests.All<ScrollBar>(editor.Element).First(b => b.Orientation == Orientation.Vertical);
    }

    // Where the text may be drawn up to: left of the bar's room and the padding, bar or not.
    private static double VisibleRight(INoteEditor editor) {
      ScrollBar bar = Bar(editor);
      return editor.Element.ActualWidth - editor.Padding.Right - (bar.Width + bar.Margin.Left + bar.Margin.Right);
    }

    // The editor as drawn, one pixel per unit.
    internal static BitmapSource Shot(FrameworkElement element) {
      int width = (int)Math.Ceiling(element.ActualWidth), height = (int)Math.Ceiling(element.ActualHeight);
      DrawingVisual visual = new DrawingVisual();
      using (DrawingContext dc = visual.RenderOpen()) {
        dc.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, element.ActualWidth, element.ActualHeight));
      }
      RenderTargetBitmap bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
      bitmap.Render(visual);
      return bitmap;
    }

    // The right-most column left of `before` in rows top..bottom whose colour differs from the colour at x = 2.
    private static int RightmostDrawn(BitmapSource shot, int top, int bottom, int before) {
      int width = shot.PixelWidth;
      int[] pixels = new int[width * shot.PixelHeight];
      shot.CopyPixels(pixels, width * 4, 0);
      int found = -1;
      for (int y = top; y < bottom; y++) {
        int background = pixels[y * width + 2];
        for (int x = before - 1; x > found; x--) {
          if (pixels[y * width + x] != background) {
            found = x;
            break;
          }
        }
      }
      return found;
    }

    [Fact]
    public void A_long_line_is_cut_at_the_same_place_with_the_bar_hidden_or_shown() {
      InNote((window, editor) => {
        Assert.False(Bar(editor).IsVisible, "The bar should be hidden at first.");
        Rect row = editor.GetRectFromCharacterIndex(0);
        int top = (int)row.Top + 1, bottom = (int)row.Bottom - 1;
        int before = (int)Math.Floor(editor.Element.ActualWidth);
        int hidden = RightmostDrawn(Shot(editor.Element), top, bottom, before);
        // The bar comes: more lines than fit.
        editor.Select(editor.Text.Length, 0);
        editor.SelectedText = string.Concat(Enumerable.Range(0, 40).Select(i => "\r\nMore " + i));
        WpfAppHost.Pump();
        editor.ScrollToHome();
        WpfAppHost.Pump();
        ScrollBar bar = Bar(editor);
        Assert.True(bar.IsVisible, "The bar should show at this height.");
        Assert.Equal(row.Top, editor.GetRectFromCharacterIndex(0).Top, 1);
        int shown = RightmostDrawn(Shot(editor.Element), top, bottom, (int)bar.TranslatePoint(new Point(0, 0), editor.Element).X);
        Assert.True(shown > 0, "Nothing drawn with the bar shown.");
        Assert.True(Math.Abs(hidden - shown) <= 1, $"Cut at {hidden} with the bar hidden, at {shown} with it shown.");
        Assert.True(hidden <= VisibleRight(editor), $"Drawn up to {hidden}, into the bar's room from {VisibleRight(editor):0.#}.");
      });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_the_bar_hidden_the_end_of_a_long_line_scrolls_clear_of_the_bar_s_room(bool marks) {
      InNote((window, editor) => {
        if (marks) {
          LiveHighlightTests.Named<Button>(window, "ButtonMarks").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
          WpfAppHost.Pump();
        }
        Assert.False(Bar(editor).IsVisible, "The bar should be hidden at first.");
        editor.Focus();
        editor.Select(Long.Length, 0);
        editor.ScrollToHorizontalOffset(100000);
        WpfAppHost.Pump();
        Assert.True(editor.HorizontalOffset > 0);
        Rect end = editor.GetRectFromCharacterIndex(Long.Length - 1, true);
        // Room for the mark after the line's end (see ParagraphMarkScrollTests): about one letter.
        double room = marks ? new FormattedText("¶", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
          editor.Typeface, editor.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(editor.Element).PixelsPerDip).WidthIncludingTrailingWhitespace : 0;
        Assert.True(end.Right + room <= VisibleRight(editor) + 0.5, $"The line ends at {end.Right:0.#} (+{room:0.#}), past {VisibleRight(editor):0.#}; vp {((ICSharpCode.AvalonEdit.TextEditor)editor.Element).ViewportWidth:0.#} ext {((ICSharpCode.AvalonEdit.TextEditor)editor.Element).ExtentWidth:0.#} off {editor.HorizontalOffset:0.#}.");
      });
    }

    [Fact]
    public void With_the_bar_hidden_a_click_in_the_bar_s_room_goes_to_the_letter_at_the_edge() {
      InNote((window, editor) => {
        Assert.False(Bar(editor).IsVisible, "The bar should be hidden at first.");
        Rect row = editor.GetRectFromCharacterIndex(0);
        double edge = VisibleRight(editor);
        RawMouse.Clicks(editor.Element, new Point(edge + 6, row.Top + row.Height / 2), 1, 0);
        WpfAppHost.Pump();
        Rect caret = editor.GetRectFromCharacterIndex(editor.CaretIndex);
        Assert.Equal(0, editor.GetLineIndexFromCharacterIndex(editor.CaretIndex));
        Assert.InRange(caret.Left, edge - 2 * row.Height, edge + 0.5);
      });
    }
  }
}
