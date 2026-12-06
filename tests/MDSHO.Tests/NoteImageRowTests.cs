using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ICSharpCode.AvalonEdit;
using MDSHO.Core;
using MDSHO.Editors;
using MDSHO.Helpers;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A row with an image is as tall as the image: the current-line shade covers it, the paragraph mark sits at its
  /// foot after the image as letters do, the selection is laid over the picture, the scroll bar knows its height, and
  /// live highlights leave a selection with an image alone.
  /// </summary>
  public class NoteImageRowTests {
    private static readonly int T = NoteImageText.TokenLength;

    private static void InNote(Func<string> text, Action<TextEditWindow, AvalonNoteEditor> check) => NoteImageEditorTests.InNote(text, check);

    private static Image TheImage(INoteEditor editor) => Assert.Single(NoteImageEditorTests.Images(editor));

    private static Rect Bounds(FrameworkElement element, Visual to) {
      return element.TransformToVisual(to).TransformBounds(new Rect(element.RenderSize));
    }

    [Fact]
    public void The_current_line_shade_covers_the_whole_row_of_an_image() {
      InNote(() => "a" + NoteImageEditorTests.Image(80, 120) + "\r\nb", (window, editor) => {
        editor.Focus();
        editor.Select(1 + T, 0);
        WpfAppHost.Pump();
        Rectangle shade = Assert.Single(LiveHighlightTests.Named<Canvas>(window, "LineLayer").Children.OfType<Rectangle>());
        Rect image = Bounds(TheImage(editor), LiveHighlightTests.Named<Canvas>(window, "LineLayer"));
        double top = Canvas.GetTop(shade);
        Assert.True(top <= image.Top + 0.5, top + " > " + image.Top);
        Assert.True(top + shade.Height >= image.Bottom - 0.5, (top + shade.Height) + " < " + image.Bottom);
      });
    }

    [Fact]
    public void The_paragraph_mark_of_an_image_row_sits_at_its_foot_after_the_image() {
      InNote(() => "a" + NoteImageEditorTests.Image(80, 120) + "\r\nb", (window, editor) => {
        LiveHighlightTests.Named<Button>(window, "ButtonMarks").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        WpfAppHost.Pump();
        ParagraphMark mark = Assert.Single(window.ParagraphMarks, m => m.Mark == "¶" && m.Index == 1 + T);
        Rect image = Bounds(TheImage(editor), LiveHighlightTests.Named<Canvas>(window, "MarkLayer"));
        Assert.True(mark.At.X >= image.Right - 0.5, mark.At.X + " < " + image.Right);
        // In the bottom row's worth of text, where the letters of that row are.
        double letters = editor.GetRectFromCharacterIndex(1 + T + 2).Height;
        Assert.InRange(mark.At.Y, image.Bottom - letters - 1, image.Bottom);
      });
    }

    [Fact]
    public void A_selected_image_has_the_selection_laid_over_it() {
      InNote(() => "a" + NoteImageEditorTests.Image(80, 40, Colors.Red) + "b", (window, editor) => {
        editor.Focus();
        Color Middle() {
          FrameworkElement box = editor.Element;
          Rect image = Bounds(TheImage(editor), box);
          RenderTargetBitmap shot = new RenderTargetBitmap((int)Math.Ceiling(box.ActualWidth), (int)Math.Ceiling(box.ActualHeight), 96, 96, PixelFormats.Pbgra32);
          shot.Render(box);
          byte[] pixel = new byte[4];
          shot.CopyPixels(new Int32Rect((int)(image.Left + image.Width / 2), (int)(image.Top + image.Height / 2), 1, 1), pixel, 4, 0);
          return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
        }
        editor.Select(0, 0);
        WpfAppHost.Pump();
        Assert.Equal(Colors.Red, Middle());
        editor.Select(1, T);
        WpfAppHost.Pump();
        Assert.NotEqual(Colors.Red, Middle());
        editor.Select(0, 1);
        WpfAppHost.Pump();
        Assert.Equal(Colors.Red, Middle());
      });
    }

    [Fact]
    public void The_scroll_bar_knows_the_height_of_image_rows_far_down() {
      string text = null;
      InNote(() => text = string.Join("\r\n", Enumerable.Range(1, 300).Select(i => i == 280 ? NoteImageEditorTests.Image(50, 400) : "Line " + i)), (window, editor) => {
        TextEditor box = (TextEditor)editor.Element;
        WpfAppHost.Pump();
        double before = box.ExtentHeight;
        editor.ScrollToEnd();
        WpfAppHost.Pump();
        Assert.InRange(box.ExtentHeight, before - 1, before + 1);
        Assert.True(before > 299 * box.TextArea.TextView.DefaultLineHeight + 400 / NoteImageEditorTests.Dpi(editor) - 1);
      });
    }

    [Fact]
    public void A_selection_with_an_image_lights_up_nothing() {
      string token = null;
      InNote(() => "ab" + (token = NoteImageEditorTests.Image(20, 20)) + " ab" + token, (window, editor) => {
        editor.Focus();
        editor.Select(0, 2 + T);
        WpfAppHost.Pump();
        Assert.Empty(window.LiveMatches);
        Assert.Empty(LiveHighlightTests.LiveShapes(window));
        Assert.Equal(Visibility.Collapsed, LiveHighlightTests.Named<TextBlock>(window, "TextMatchCount").Visibility);
        // Plain text still lights up elsewhere.
        editor.Select(0, 2);
        WpfAppHost.Pump();
        Assert.Equal(new[] { (2 + T + 1, 2) }, window.LiveMatches.ToArray());
      });
    }
  }
}
