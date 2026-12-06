using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Copy, cut and drag from a note with images: other apps get the text without the images (and a picture when just
  /// one image is selected); MDSHO gets the text with its images and their bytes, so a paste in any note shows them,
  /// even after the image was cleaned away.
  /// </summary>
  public class NoteImageCopyTests {
    private static readonly int T = NoteImageText.TokenLength;

    private static IDataObject Copy(AvalonNoteEditor editor, RoutedUICommand command) {
      IDataObject copied = null;
      Action<IDataObject> real = editor.ClipboardTarget;
      editor.ClipboardTarget = d => copied = d;
      try {
        command.Execute(null, editor.InputElement);
        WpfAppHost.Pump();
      } finally {
        editor.ClipboardTarget = real;
      }
      return copied;
    }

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

    // A second note window of the same group.
    private static void InOtherNote(LiveHighlightTests.Fixture f, Action<AvalonNoteEditor> check) {
      TextEditWindow other = LiveHighlightTests.Open(f, "note");
      LiveHighlightTests.Shown(other, () => check(Assert.IsType<AvalonNoteEditor>(other.Editor)));
    }

    private static void InNote(LiveHighlightTests.Fixture f, string text, Action<AvalonNoteEditor> check) {
      TextEditWindow window = LiveHighlightTests.Open(f, "note");
      window.Shortcut.SaveNoteText(text);
      window = TextEditWindow.ForNote(window.Shortcut);
      LiveHighlightTests.Shown(window, () => check(Assert.IsType<AvalonNoteEditor>(window.Editor)));
    }

    [Fact]
    public void Copied_text_with_an_image_is_plain_text_for_other_apps_and_whole_for_another_note() {
      LiveHighlightTests.WithGroup(f => {
        string token = NoteImageEditorTests.Image(30, 20);
        IDataObject copied = null;
        InNote(f, "see " + token + " here", editor => {
          editor.SelectAll();
          copied = Copy(editor, ApplicationCommands.Copy);
          Assert.Equal("see " + token + " here", editor.Text);
        });
        Assert.Equal("see  here", copied.GetData(DataFormats.UnicodeText));
        Assert.Equal("see  here", copied.GetData(DataFormats.Text));
        Assert.True(copied.GetDataPresent(NoteClipboard.Format));
        InOtherNote(f, editor => {
          editor.Text = "ab";
          editor.Select(1, 0);
          Paste(editor, copied);
          Assert.Equal("asee " + token + " hereb", editor.Text);
          Assert.Single(NoteImageEditorTests.Images(editor));
        });
      });
    }

    [Fact]
    public void A_paste_brings_back_an_image_that_was_cleaned_away() {
      LiveHighlightTests.WithGroup(f => {
        string token = NoteImageEditorTests.Image(30, 20);
        string hash = NoteImageText.HashAt(token, 0);
        IDataObject copied = null;
        InNote(f, token, editor => {
          editor.SelectAll();
          copied = Copy(editor, ApplicationCommands.Copy);
        });
        byte[] png = DataStore.NoteImages.Get(hash).Png;
        DataStore.NoteImages.Delete(hash);
        InOtherNote(f, editor => {
          Paste(editor, copied);
          Assert.Equal(token, editor.Text);
          Assert.Equal(png, DataStore.NoteImages.Get(hash).Png);
          Assert.Single(NoteImageEditorTests.Images(editor));
        });
      });
    }

    [Fact]
    public void Cut_takes_the_image_out_and_undo_puts_it_back() {
      string token = null;
      NoteImageEditorTests.InNote(() => "a" + (token = NoteImageEditorTests.Image(20, 20)) + "b", (window, editor) => {
        editor.Focus();
        editor.Select(1, T);
        IDataObject cut = Copy(editor, ApplicationCommands.Cut);
        Assert.Equal("ab", editor.Text);
        Assert.True(cut.GetDataPresent(NoteClipboard.Format));
        Assert.True(editor.Undo());
        Assert.Equal("a" + token + "b", editor.Text);
        Assert.Single(NoteImageEditorTests.Images(editor));
      });
    }

    [Fact]
    public void A_single_selected_image_is_copied_as_a_picture_too() {
      NoteImageEditorTests.InNote(() => "a" + NoteImageEditorTests.Image(40, 30) + "b", (window, editor) => {
        editor.Select(1, T);
        IDataObject copied = Copy(editor, ApplicationCommands.Copy);
        Assert.False(copied.GetDataPresent(DataFormats.UnicodeText));
        BitmapSource picture = Assert.IsAssignableFrom<BitmapSource>(copied.GetData(DataFormats.Bitmap));
        Assert.Equal((40, 30), (picture.PixelWidth, picture.PixelHeight));
        MemoryStream png = Assert.IsType<MemoryStream>(copied.GetData("PNG"));
        Assert.Equal(DataStore.NoteImages.Get(NoteImageText.Find(editor.Text).Single().Hash).Png, png.ToArray());
        // Pasted back in the note, it is the image again.
        editor.Select(editor.Text.Length, 0);
        Paste(editor, copied);
        Assert.Equal(2, NoteImageText.Find(editor.Text).Count());
      });
    }

    [Fact]
    public void Text_without_images_is_copied_as_before() {
      NoteImageEditorTests.InNote(() => "plain words", (window, editor) => {
        editor.Select(0, 5);
        IDataObject copied = Copy(editor, ApplicationCommands.Copy);
        Assert.Equal("plain", copied.GetData(DataFormats.UnicodeText));
        Assert.False(copied.GetDataPresent(NoteClipboard.Format));
      });
    }

    [Fact]
    public void A_drag_gives_other_apps_plain_text_and_a_drop_in_a_note_keeps_the_image() {
      string token = null;
      NoteImageEditorTests.InNote(() => "a" + (token = NoteImageEditorTests.Image(20, 20)) + "b", (window, editor) => {
        editor.SelectAll();
        DataObject dragged = new DataObject(DataFormats.UnicodeText, editor.SelectedText);
        DataObjectCopyingEventArgs copying = new DataObjectCopyingEventArgs(dragged, true) { RoutedEvent = DataObject.CopyingEvent };
        editor.InputElement.RaiseEvent(copying);
        Assert.Equal("ab", copying.DataObject.GetData(DataFormats.UnicodeText));
        Assert.True(copying.DataObject.GetDataPresent(NoteClipboard.Format));
        DataObjectPastingEventArgs pasting = new DataObjectPastingEventArgs(copying.DataObject, true, DataFormats.UnicodeText) { RoutedEvent = DataObject.PastingEvent };
        editor.InputElement.RaiseEvent(pasting);
        Assert.Equal("a" + token + "b", pasting.DataObject.GetData(DataFormats.UnicodeText));
      });
    }

    [Fact]
    public void An_image_whose_bytes_do_not_match_its_hash_is_not_kept() {
      LiveHighlightTests.WithGroup(f => {
        string token = NoteImageText.Token(NoteImageText.HashOf(new byte[] { 7 }));
        JsonObject payload = new JsonObject {
          ["text"] = "x" + token,
          ["images"] = new JsonArray(new JsonObject {
            ["hash"] = NoteImageText.HashAt(token, 0), ["width"] = 1, ["height"] = 1, ["png"] = Convert.ToBase64String(new byte[] { 8 })
          })
        };
        DataObject data = new DataObject();
        data.SetData(NoteClipboard.Format, payload.ToJsonString());
        InOtherNote(f, editor => {
          Paste(editor, data);
          Assert.Equal("x" + token, editor.Text);
          Assert.Empty(DataStore.NoteImages.Hashes());
        });
      });
    }
  }
}
