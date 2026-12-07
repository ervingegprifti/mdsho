using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// An image in a note's text shows where its token is, as one character for the caret, the selection, Delete,
  /// Backspace and undo. It is drawn one image pixel to one screen pixel, made smaller to fit the width of the text,
  /// never bigger.
  /// </summary>
  public class NoteImageEditorTests {

    /// <summary>A PNG of one colour.</summary>
    internal static byte[] Png(int width, int height, Color? color = null) {
      WriteableBitmap bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
      Color c = color ?? Colors.SteelBlue;
      int[] pixels = Enumerable.Repeat(c.A << 24 | c.R << 16 | c.G << 8 | c.B, width * height).ToArray();
      bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
      PngBitmapEncoder encoder = new PngBitmapEncoder();
      encoder.Frames.Add(BitmapFrame.Create(bitmap));
      using (MemoryStream stream = new MemoryStream()) {
        encoder.Save(stream);
        return stream.ToArray();
      }
    }

    /// <summary>Keeps a PNG of this size and gives its token.</summary>
    internal static string Image(int width, int height, Color? color = null) {
      return NoteImageText.Token(DataStore.NoteImages.Add(Png(width, height, color), width, height));
    }

    internal static void InNote(Func<string> text, Action<TextEditWindow, AvalonNoteEditor> check) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(text());
        window = TextEditWindow.ForNote(window.Shortcut);
        LiveHighlightTests.Shown(window, () => check(window, Assert.IsType<AvalonNoteEditor>(window.Editor)));
      });
    }

    internal static List<T> All<T>(DependencyObject root) where T : DependencyObject {
      List<T> found = new List<T>();
      for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
        DependencyObject child = VisualTreeHelper.GetChild(root, i);
        if (child is T t) {
          found.Add(t);
        }
        found.AddRange(All<T>(child));
      }
      return found;
    }

    internal static List<Image> Images(INoteEditor editor) => All<Image>(editor.Element).Where(i => i.Tag is string).ToList();

    internal static double Dpi(INoteEditor editor) => VisualTreeHelper.GetDpi(editor.Element).DpiScaleX;

    internal static double TextWidth(INoteEditor editor) {
      return ((ICSharpCode.AvalonEdit.TextEditor)editor.Element).TextArea.TextView.ActualWidth;
    }

    private static readonly int T = NoteImageText.TokenLength;

    // ---- Shown ----

    [Fact]
    public void An_image_shows_where_its_token_is_one_image_pixel_to_one_screen_pixel() {
      string token = null;
      InNote(() => "Look:" + (token = Image(120, 60)) + "\r\nnext", (window, editor) => {
        Image image = Assert.Single(Images(editor));
        Assert.Equal(NoteImageText.HashAt(token, 0), image.Tag);
        Assert.Equal(120 / Dpi(editor), image.Width, 2);
        Assert.Equal(60 / Dpi(editor), image.Height, 2);
        BitmapSource source = Assert.IsAssignableFrom<BitmapSource>(image.Source);
        Assert.Equal((120, 60), (source.PixelWidth, source.PixelHeight));
        // As tall as its row: the next line starts below it.
        Assert.True(editor.GetRectFromCharacterIndex(5 + T + 2).Top >= editor.GetRectFromCharacterIndex(0).Top + image.Height);
      });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_wide_image_is_made_smaller_to_fit_the_text_width_with_wrap_on_or_off(bool wrap) {
      InNote(() => Image(4000, 400), (window, editor) => {
        editor.WrapText = wrap;
        WpfAppHost.Pump();
        Image image = Assert.Single(Images(editor));
        // Room is kept for the vertical scroll bar, shown or not, so the picture's height doesn't depend on it.
        System.Windows.Controls.Primitives.ScrollBar bar = All<System.Windows.Controls.Primitives.ScrollBar>(editor.Element).First(b => b.Orientation == Orientation.Vertical);
        double sides = bar.Margin.Left + bar.Margin.Right;
        double room = TextWidth(editor) + (bar.ActualWidth > 0 ? bar.ActualWidth + sides : 0) - (bar.Width + sides);
        Assert.InRange(image.Width, room - 4, room);
        Assert.Equal(image.Width / 10, image.Height, 1);
        Assert.Equal(0, editor.HorizontalOffset);
      });
    }

    [Fact]
    public void A_wide_image_follows_the_window_width() {
      InNote(() => Image(4000, 400), (window, editor) => {
        double before = Assert.Single(Images(editor)).Width;
        window.Width -= 100;
        WpfAppHost.Pump();
        double after = Assert.Single(Images(editor)).Width;
        Assert.InRange(before - after, 95, 105);
      });
    }

    [Fact]
    public void An_image_whose_bytes_are_not_here_shows_a_box_that_says_so() {
      string hash = NoteImageText.HashOf(new byte[] { 9, 9, 9 });
      InNote(() => "a" + NoteImageText.Token(hash) + "b", (window, editor) => {
        Assert.Empty(Images(editor));
        Border missing = Assert.Single(All<Border>(editor.Element), b => (b.Tag as string) == "MissingImage");
        Assert.Equal((120.0, 80.0), (missing.Width, missing.Height));
        Assert.Contains(All<TextBlock>(missing), t => t.Text == "Image missing");
      });
    }

    // ---- One character ----

    [Fact]
    public void The_arrow_keys_step_over_an_image_and_shift_selects_it_whole() {
      InNote(() => "a" + Image(20, 20) + "b", (window, editor) => {
        editor.Focus();
        editor.Select(1, 0);
        RawKeys.Press(editor.InputElement, Key.Right);
        Assert.Equal(1 + T, editor.CaretIndex);
        RawKeys.Press(editor.InputElement, Key.Left);
        Assert.Equal(1, editor.CaretIndex);
        RawKeys.Press(editor.InputElement, Key.Right, ModifierKeys.Shift);
        Assert.Equal((1, T), (editor.SelectionStart, editor.SelectionLength));
      });
    }

    [Fact]
    public void Backspace_and_delete_take_the_whole_image_and_undo_brings_it_back() {
      string token = null;
      InNote(() => "a" + (token = Image(20, 20)) + "b", (window, editor) => {
        string all = editor.Text;
        editor.Focus();
        editor.Select(1 + T, 0);
        RawKeys.Press(editor.InputElement, Key.Back);
        Assert.Equal("ab", editor.Text);
        Assert.True(editor.Undo());
        Assert.Equal(all, editor.Text);
        Assert.Single(Images(editor));
        Assert.True(editor.Redo());
        Assert.Equal("ab", editor.Text);
        Assert.True(editor.Undo());
        editor.Select(1, 0);
        RawKeys.Press(editor.InputElement, Key.Delete);
        Assert.Equal("ab", editor.Text);
      });
    }

    // Ctrl+D on a line with an image gives the image again, as a copy and paste in the note does; undo takes it away.
    [Fact]
    public void Ctrl_d_duplicates_a_line_with_its_image() {
      string token = null;
      InNote(() => "a" + (token = Image(20, 20)) + "b\r\nnext", (window, editor) => {
        editor.Select(1 + T, 0);
        RawKeys.Press(editor.InputElement, Key.D, ModifierKeys.Control);
        Assert.Equal("a" + token + "b\r\na" + token + "b\r\nnext", editor.Text);
        Assert.Equal(1 + T, editor.CaretIndex);
        WpfAppHost.Pump();
        Assert.Equal(2, Images(editor).Count);
        // The image alone, selected.
        editor.Select(1, T);
        RawKeys.Press(editor.InputElement, Key.D, ModifierKeys.Control);
        Assert.Equal("a" + token + token + "b\r\na" + token + "b\r\nnext", editor.Text);
        Assert.Equal((1 + T, T), (editor.SelectionStart, editor.SelectionLength));
        Assert.True(editor.Undo());
        Assert.Equal("a" + token + "b\r\na" + token + "b\r\nnext", editor.Text);
      });
    }

    [Fact]
    public void A_place_inside_an_image_moves_behind_it() {
      InNote(() => "a" + Image(20, 20) + "b", (window, editor) => {
        editor.Select(5, 0);
        Assert.Equal(1 + T, editor.CaretIndex);
        editor.Select(0, 3);
        Assert.Equal((0, 1 + T), (editor.SelectionStart, editor.SelectionLength));
      });
    }

    [Fact]
    public void Ctrl_arrows_and_ctrl_backspace_treat_an_image_as_a_word_of_its_own() {
      string token = Convert.ToString(NoteImageText.Marker) + new string('', 32);
      string text = "x." + token + token + ".y";
      Assert.Equal(2, TextBoxWords.Next(text, 1));
      Assert.Equal(2 + T, TextBoxWords.Next(text, 2));
      Assert.Equal(2 + 2 * T, TextBoxWords.Next(text, 2 + T));
      Assert.Equal(2 + T, TextBoxWords.Previous(text, 2 + 2 * T));
      Assert.Equal(2, TextBoxWords.Previous(text, 2 + T));
      Assert.Equal(2 + 2 * T, TextBoxWords.Previous(text, text.Length - 1));
    }

    [Fact]
    public void Comments_and_snippets_show_tokens_as_their_text() {
      LiveHighlightTests.WithGroup(f => {
        string token = Image(20, 20);
        f.Group.SaveComment("a" + token);
        TextEditWindow window = TextEditWindow.ForComment(f.Group);
        LiveHighlightTests.Shown(window, () => {
          Assert.IsType<TextBoxEditor>(window.Editor);
          Assert.Equal("a" + token, window.Editor.Text);
          Assert.Empty(All<Image>(window.Editor.Element).Where(i => i.Tag is string));
        });
      });
    }
  }
}
