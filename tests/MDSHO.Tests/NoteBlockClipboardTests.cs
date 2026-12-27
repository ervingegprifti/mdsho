using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MDSHO.Core;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Copy, cut and paste of a block of a note, on a clipboard of the test's own. A paste puts a copied block back as a
  /// block; text copied in the normal way is pasted as before.
  /// </summary>
  public class NoteBlockClipboardTests {

    private static void InNote(string text, Action<AvalonNoteEditor> check, string font = "Consolas") {
      NoteBlockSelectionTests.InNote(text, (window, editor) => check(editor), font);
    }

    private static void Block(AvalonNoteEditor editor, int line, int column, int toLine, int toColumn) =>
      NoteBlockSelectionTests.AltDrag(editor, line, column, toLine, toColumn);

    private static IDataObject Copy(AvalonNoteEditor editor, RoutedUICommand command = null) {
      IDataObject copied = null;
      Action<IDataObject> real = editor.ClipboardTarget;
      editor.ClipboardTarget = d => copied = d;
      try {
        (command ?? ApplicationCommands.Copy).Execute(null, editor.InputElement);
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

    private static DataObject Plain(string text) {
      DataObject data = new DataObject();
      data.SetData(DataFormats.UnicodeText, text);
      return data;
    }

    private static void Undo(AvalonNoteEditor editor) => RawKeys.Press(editor.InputElement, Key.Z, ModifierKeys.Control);

    [Fact]
    public void Copy_gives_other_apps_one_line_of_text_per_row() {
      InNote("ab12cd\r\nab\r\nab34cd", editor => {
        Block(editor, 0, 2, 2, 4);
        IDataObject copied = Copy(editor);
        Assert.Equal("12\r\n\r\n34", copied.GetData(DataFormats.UnicodeText));
        Assert.Equal("12\r\n\r\n34", copied.GetData(DataFormats.Text));
        Assert.Equal("ab12cd\r\nab\r\nab34cd", editor.Text);
        Assert.Equal(3, editor.BlockRows);
      });
    }

    [Fact]
    public void A_copied_block_has_the_marks_of_visual_studio_and_notepad_plus_plus() {
      InNote("ab12\r\nab34", editor => {
        Block(editor, 0, 2, 1, 4);
        IDataObject copied = Copy(editor);
        Assert.True(copied.GetDataPresent("MSDEVColumnSelect"));
        Assert.Equal(new byte[] { 2 }, ((MemoryStream)copied.GetData("Borland IDE Block Type")).ToArray());
      });
    }

    [Fact]
    public void Text_selected_in_the_normal_way_has_no_marks_of_a_block() {
      InNote("ab12\r\nab34", editor => {
        editor.Select(2, 6);
        IDataObject copied = Copy(editor);
        Assert.Equal("12\r\nab", copied.GetData(DataFormats.UnicodeText));
        Assert.Equal(2, copied.GetFormats(false).Length);
        editor.Select(0, 0);
        Paste(editor, copied);
        Assert.Equal("12\r\nabab12\r\nab34", editor.Text);
      });
    }

    [Fact]
    public void Cut_takes_only_the_block_out_and_one_undo_brings_it_back() {
      InNote("ab12cd\r\nab\r\nab34cd", editor => {
        Block(editor, 0, 2, 2, 4);
        IDataObject cut = Copy(editor, ApplicationCommands.Cut);
        Assert.Equal("12\r\n\r\n34", cut.GetData(DataFormats.UnicodeText));
        Assert.Equal("abcd\r\nab\r\nabcd", editor.Text);
        Undo(editor);
        Assert.Equal("ab12cd\r\nab\r\nab34cd", editor.Text);
      });
    }

    [Fact]
    public void A_pasted_block_pushes_the_rest_of_each_line_right() {
      InNote("12 x\r\n34 y\r\nabcd\r\nabcd", editor => {
        Block(editor, 0, 0, 1, 2);
        IDataObject copied = Copy(editor);
        editor.Select(editor.Text.IndexOf("abcd", StringComparison.Ordinal) + 1, 0);
        Paste(editor, copied);
        Assert.Equal("12 x\r\n34 y\r\na12bcd\r\na34bcd", editor.Text);
        // The cursor is after the last line of it.
        Assert.Equal((editor.Text.Length - 3, 0), (editor.CaretIndex, editor.SelectionLength));
        Assert.Equal(0, editor.BlockRows);
        Undo(editor);
        Assert.Equal("12 x\r\n34 y\r\nabcd\r\nabcd", editor.Text);
      });
    }

    [Fact]
    public void A_pasted_block_adds_spaces_to_short_lines_and_lines_at_the_end() {
      InNote("1a\r\n2b\r\n3c\r\n4d\r\nlong line\r\nxy", editor => {
        Block(editor, 0, 0, 3, 2);
        IDataObject copied = Copy(editor);
        editor.Select(editor.Text.IndexOf(" line", StringComparison.Ordinal), 0);
        Paste(editor, copied);
        Assert.Equal("1a\r\n2b\r\n3c\r\n4d\r\nlong1a line\r\nxy  2b\r\n    3c\r\n    4d", editor.Text);
      });
    }

    [Fact]
    public void An_empty_row_of_a_pasted_block_adds_no_spaces() {
      InNote("ab12\r\n\r\nab34\r\nlong\r\n\r\n", editor => {
        Block(editor, 0, 2, 2, 4);
        IDataObject copied = Copy(editor);
        editor.Select(editor.Text.IndexOf("long", StringComparison.Ordinal) + 4, 0);
        Paste(editor, copied);
        Assert.Equal("ab12\r\n\r\nab34\r\nlong12\r\n\r\n    34", editor.Text);
      });
    }

    [Fact]
    public void A_block_pasted_over_a_normal_selection_takes_its_place() {
      InNote("12\r\n34\r\nabXXcd\r\nabcd", editor => {
        Block(editor, 0, 0, 1, 2);
        IDataObject copied = Copy(editor);
        editor.Select(editor.Text.IndexOf("XX", StringComparison.Ordinal), 2);
        Paste(editor, copied);
        Assert.Equal("12\r\n34\r\nab12cd\r\nab34cd", editor.Text);
      });
    }

    [Theory]
    [InlineData("Consolas")]
    [InlineData("Segoe UI")]
    public void A_block_cut_and_pasted_at_once_is_back_where_it_was(string font) {
      const string text = "iiiiiiiiiiiiiiiiii\r\nWWWWWWWWW\r\nab\r\nmixed Words il";
      InNote(text, editor => {
        editor.Select(3, 0);
        foreach (Key key in new[] { Key.Right, Key.Right, Key.Right, Key.Right, Key.Right, Key.Right, Key.Down, Key.Down, Key.Down }) {
          RawKeys.PressWithAlt(editor.InputElement, key, shift: true);
        }
        IDataObject cut = Copy(editor, ApplicationCommands.Cut);
        Assert.NotEqual(text, editor.Text);
        Paste(editor, cut);
        Assert.Equal(text, editor.Text);
      }, font);
    }

    [Fact]
    public void A_block_pasted_over_a_block_of_other_height_goes_in_from_its_top() {
      InNote("12\r\n34\r\naXc\r\naXc\r\naXc", editor => {
        Block(editor, 0, 0, 1, 2);
        IDataObject copied = Copy(editor);
        Block(editor, 2, 1, 4, 2);
        Paste(editor, copied);
        Assert.Equal("12\r\n34\r\na12c\r\na34c\r\nac", editor.Text);
      });
    }

    [Fact]
    public void One_line_of_text_pasted_into_a_block_goes_on_every_line() {
      InNote("a1b\r\na2b\r\na", editor => {
        Block(editor, 0, 1, 2, 2);
        Paste(editor, Plain("--"));
        Assert.Equal("a--b\r\na--b\r\na--", editor.Text);
        RawKeys.Type(editor.InputElement, "!");
        Assert.Equal("a--!b\r\na--!b\r\na--!", editor.Text);
        Undo(editor);
        Undo(editor);
        Assert.Equal("a1b\r\na2b\r\na", editor.Text);
      });
    }

    [Fact]
    public void Several_lines_of_normal_text_pasted_into_a_block_take_its_place_at_its_top() {
      InNote("a1b\r\na2b", editor => {
        Block(editor, 0, 1, 1, 2);
        Paste(editor, Plain("x\r\ny"));
        Assert.Equal("ax\r\nyb\r\nab", editor.Text);
        Assert.Equal((5, 0), (editor.CaretIndex, editor.BlockRows));
      });
    }

    [Theory]
    [InlineData("MSDEVColumnSelect")]
    [InlineData("Borland IDE Block Type")]
    public void A_block_from_visual_studio_or_notepad_plus_plus_is_pasted_as_a_block(string mark) {
      InNote("abcd\r\nabcd", editor => {
        // They end every row, the last one too.
        DataObject data = Plain("12\r\n34\r\n");
        data.SetData(mark, new MemoryStream(new byte[] { 2 }));
        editor.Select(2, 0);
        Paste(editor, data);
        Assert.Equal("ab12cd\r\nab34cd", editor.Text);
      });
    }

    [Fact]
    public void Borlands_mark_with_another_kind_is_not_a_block() {
      InNote("abcd\r\nabcd", editor => {
        DataObject data = Plain("12\r\n34");
        data.SetData("Borland IDE Block Type", new MemoryStream(new byte[] { 1 }));
        editor.Select(2, 0);
        Paste(editor, data);
        Assert.Equal("ab12\r\n34cd\r\nabcd", editor.Text);
      });
    }

    [Fact]
    public void With_wrap_text_on_a_copied_block_is_pasted_as_normal_text() {
      InNote("ab12\r\nab34", editor => {
        Block(editor, 0, 2, 1, 4);
        IDataObject copied = Copy(editor);
        editor.WrapText = true;
        WpfAppHost.Pump();
        editor.Select(0, 0);
        Paste(editor, copied);
        Assert.Equal("12\r\n34ab12\r\nab34", editor.Text);
      });
    }

    [Fact]
    public void Pictures_in_a_block_are_copied_and_pasted_with_it() {
      string token = null;
      NoteImageEditorTests.InNote(() => (token = NoteImageEditorTests.Image(14, 14)) + "x\r\n1234567\r\nend", (window, editor) => {
        editor.WrapText = false;
        editor.FontFamily = new FontFamily("Consolas");
        WpfAppHost.Pump();
        editor.Select(0, 0);
        RawKeys.PressWithAlt(editor.InputElement, Key.Right, shift: true);
        RawKeys.PressWithAlt(editor.InputElement, Key.Down, shift: true);
        string[] rows = editor.SelectedText.Split("\r\n");
        Assert.Equal(token, rows[0]);
        IDataObject copied = Copy(editor);
        Assert.Equal("\r\n" + rows[1], copied.GetData(DataFormats.UnicodeText));
        editor.Select(editor.Text.Length, 0);
        Paste(editor, copied);
        Assert.Equal(2, NoteImageText.Find(editor.Text).Count());
        Assert.Contains("end" + token + "\r\n", editor.Text);
        Assert.EndsWith(" " + rows[1], editor.Text);
      });
    }

    [Fact]
    public void A_covered_word_in_a_block_is_copied_as_it_is() {
      RedactionBarTests.InNote("say Falcon now\r\nsay 1234567890 now", "Falcon", (window, editor) => {
        editor.WrapText = false;
        editor.FontFamily = new FontFamily("Consolas");
        WpfAppHost.Pump();
        Block(editor, 1, 4, 0, 12);
        Assert.Equal("Falcon\r\n12345678", Copy(editor).GetData(DataFormats.UnicodeText));
      });
    }
  }
}
