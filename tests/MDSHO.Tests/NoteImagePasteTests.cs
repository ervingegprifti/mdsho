using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Pasting a picture in a note: a screenshot (PNG or bitmap on the clipboard) or image files copied in Explorer go in
  /// at the caret as PNG, at most 4,096 pixels on the longest side. An image over 10 MB as PNG, or one that would take a
  /// note over 50 MB of images, is refused with a message. Plain text wins over a picture, and text from other apps
  /// can't bring image tokens in.
  /// </summary>
  public class NoteImagePasteTests {
    private static readonly int T = NoteImageText.TokenLength;

    private static void Paste(AvalonNoteEditor editor, IDataObject data) {
      Func<IDataObject> real = editor.ClipboardSource;
      editor.ClipboardSource = () => data;
      try {
        ApplicationCommands.Paste.Execute(null, editor.InputElement);
        WpfAppHost.Pump();
      } finally {
        editor.ClipboardSource = real;
      }
    }

    private static DataObject PngData(byte[] png) {
      DataObject data = new DataObject();
      data.SetData("PNG", new MemoryStream(png));
      return data;
    }

    private static BitmapSource Bitmap(int width, int height) => NoteImagePictures.Decode(NoteImageEditorTests.Png(width, height));

    private static List<string> Refusals(AvalonNoteEditor editor) {
      List<string> said = new List<string>();
      editor.ImageRefused = said.Add;
      return said;
    }

    private static NoteImage Kept(string text, int nth = 0) => DataStore.NoteImages.Get(NoteImageText.Find(text).ElementAt(nth).Hash);

    [Fact]
    public void The_limits_are_4096_pixels_10_MB_an_image_and_50_MB_a_note() {
      Assert.Equal(4096, NoteImageLimits.MaxSide);
      Assert.Equal(10L * 1024 * 1024, NoteImageLimits.MaxImageBytes);
      Assert.Equal(50L * 1024 * 1024, NoteImageLimits.MaxNoteBytes);
    }

    [Fact]
    public void A_png_on_the_clipboard_goes_in_at_the_caret_as_one_undo_step() {
      NoteImageEditorTests.InNote(() => "ab", (window, editor) => {
        byte[] png = NoteImageEditorTests.Png(30, 20);
        editor.Focus();
        editor.Select(1, 0);
        Paste(editor, PngData(png));
        Assert.Equal("a" + NoteImageText.Token(NoteImageText.HashOf(png)) + "b", editor.Text);
        Assert.Equal(1 + T, editor.CaretIndex);
        Assert.Equal(png, Kept(editor.Text).Png);
        Assert.Equal((30, 20), (Kept(editor.Text).Width, Kept(editor.Text).Height));
        Assert.Single(NoteImageEditorTests.Images(editor));
        Assert.True(editor.Undo());
        Assert.Equal("ab", editor.Text);
      });
    }

    [Fact]
    public void A_bitmap_on_the_clipboard_is_kept_as_png() {
      NoteImageEditorTests.InNote(() => "", (window, editor) => {
        DataObject data = new DataObject();
        data.SetData(DataFormats.Bitmap, Bitmap(40, 10));
        Paste(editor, data);
        NoteImage image = Kept(editor.Text);
        Assert.Equal(T, editor.Text.Length);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, image.Png.Take(4));
        BitmapSource back = NoteImagePictures.Decode(image.Png);
        Assert.Equal((40, 10), (back.PixelWidth, back.PixelHeight));
      });
    }

    [Fact]
    public void Image_files_copied_in_explorer_go_in_one_after_the_other_and_other_files_are_left_out() {
      NoteImageEditorTests.InNote(() => "", (window, editor) => {
        string folder = Path.Combine(Path.GetTempPath(), "MDSHO.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
          string png = Path.Combine(folder, "a.png"), jpg = Path.Combine(folder, "b.jpg"), txt = Path.Combine(folder, "c.txt");
          File.WriteAllBytes(png, NoteImageEditorTests.Png(10, 10));
          JpegBitmapEncoder jpeg = new JpegBitmapEncoder();
          jpeg.Frames.Add(BitmapFrame.Create(Bitmap(12, 8)));
          using (FileStream s = File.Create(jpg)) {
            jpeg.Save(s);
          }
          File.WriteAllText(txt, "not an image");
          DataObject data = new DataObject();
          data.SetData(DataFormats.FileDrop, new[] { png, txt, jpg });
          Paste(editor, data);
          Assert.Equal(2 * T, editor.Text.Length);
          Assert.Equal((10, 10), (Kept(editor.Text, 0).Width, Kept(editor.Text, 0).Height));
          Assert.Equal((12, 8), (Kept(editor.Text, 1).Width, Kept(editor.Text, 1).Height));
          Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, Kept(editor.Text, 1).Png.Take(4));
        } finally {
          Directory.Delete(folder, true);
        }
      });
    }

    [Fact]
    public void A_picture_over_4096_pixels_is_made_smaller_on_its_longest_side() {
      NoteImageEditorTests.InNote(() => "", (window, editor) => {
        Paste(editor, PngData(NoteImageEditorTests.Png(5000, 100)));
        NoteImage image = Kept(editor.Text);
        Assert.Equal((4096, 82), (image.Width, image.Height));
        BitmapSource back = NoteImagePictures.Decode(image.Png);
        Assert.Equal((4096, 82), (back.PixelWidth, back.PixelHeight));
      });
    }

    [Fact]
    public void An_image_over_10_MB_as_png_is_refused_with_a_message() {
      NoteImageEditorTests.InNote(() => "ab", (window, editor) => {
        List<string> said = Refusals(editor);
        // Noise hardly compresses: 2,000 x 2,000 pixels make about 16 MB of PNG.
        Random random = new Random(1);
        WriteableBitmap noise = new WriteableBitmap(2000, 2000, 96, 96, PixelFormats.Bgra32, null);
        byte[] pixels = new byte[2000 * 2000 * 4];
        random.NextBytes(pixels);
        noise.WritePixels(new Int32Rect(0, 0, 2000, 2000), pixels, 2000 * 4, 0);
        DataObject data = new DataObject();
        data.SetData(DataFormats.Bitmap, noise);
        Paste(editor, data);
        Assert.Equal("ab", editor.Text);
        Assert.Empty(DataStore.NoteImages.Hashes());
        string message = Assert.Single(said);
        Assert.Contains("too big", message);
        Assert.Contains("10 MB", message);
      });
    }

    [Fact]
    public void An_image_that_would_take_the_note_over_its_limit_is_refused_with_a_message() {
      string first = null;
      NoteImageEditorTests.InNote(() => first = NoteImageEditorTests.Image(300, 300), (window, editor) => {
        List<string> said = Refusals(editor);
        long had = DataStore.NoteImages.Get(NoteImageText.HashAt(first, 0)).Png.Length;
        byte[] next = NoteImageEditorTests.Png(200, 200, Colors.Orange);
        editor.MaxNoteBytes = had + next.Length - 1;
        editor.Select(editor.Text.Length, 0);
        Paste(editor, PngData(next));
        Assert.Equal(first, editor.Text);
        Assert.Contains("50 MB", Assert.Single(said).Replace((had + next.Length - 1).ToString(), ""), StringComparison.Ordinal);
        // The same picture again takes no more room.
        Paste(editor, PngData(DataStore.NoteImages.Get(NoteImageText.HashAt(first, 0)).Png));
        Assert.Equal(first + first, editor.Text);
        Assert.Single(said);
      });
    }

    [Fact]
    public void Plain_text_wins_over_a_picture_and_cannot_bring_image_tokens_in() {
      NoteImageEditorTests.InNote(() => "", (window, editor) => {
        string token = NoteImageText.Token(NoteImageText.HashOf(new byte[] { 1 }));
        DataObject data = new DataObject();
        data.SetData(DataFormats.UnicodeText, "x￼y" + token + "z");
        data.SetData(DataFormats.Bitmap, Bitmap(10, 10));
        Paste(editor, data);
        Assert.Equal("xyz", editor.Text);
        Assert.Empty(DataStore.NoteImages.Hashes());
      });
    }

    [Fact]
    public void Paste_is_offered_for_a_picture_alone() {
      NoteImageEditorTests.InNote(() => "", (window, editor) => {
        DataObject data = new DataObject();
        data.SetData(DataFormats.Bitmap, Bitmap(10, 10));
        editor.ClipboardSource = () => data;
        Assert.True(ApplicationCommands.Paste.CanExecute(null, editor.InputElement));
        editor.ClipboardSource = () => new DataObject();
        Assert.False(ApplicationCommands.Paste.CanExecute(null, editor.InputElement));
      });
    }
  }
}
