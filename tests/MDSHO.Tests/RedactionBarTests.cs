using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A redacted word shows as a bar in the note's window. The bar takes the place of the word when the line is laid out,
  /// so the word is never drawn, and it is one block for the caret, the selection, Delete and Backspace.
  /// </summary>
  public class RedactionBarTests {
    private const string Text = "Project Falcon - call notes\r\nContact: Anna Keller, 555 0142\r\nFalcon starts in March";

    internal static TextView View(INoteEditor editor) => ((ICSharpCode.AvalonEdit.TextEditor)editor.Element).TextArea.TextView;

    internal static RedactionBar[] Bars(INoteEditor editor) =>
      View(editor).VisualLines.SelectMany(l => l.Elements).OfType<RedactionBar>().ToArray();

    // What is laid out now, line by line, a bar as ▬.
    internal static string Drawn(INoteEditor editor) {
      TextView view = View(editor);
      if (!view.VisualLinesValid) {
        return "";
      }
      StringBuilder drawn = new StringBuilder();
      foreach (VisualLine line in view.VisualLines) {
        foreach (VisualLineElement e in line.Elements) {
          drawn.Append(e is RedactionBar ? "▬" : view.Document.GetText(line.FirstDocumentLine.Offset + e.RelativeTextOffset, e.DocumentLength));
        }
        drawn.Append('\n');
      }
      return drawn.ToString();
    }

    internal static void InNote(string text, string words, Action<TextEditWindow, AvalonNoteEditor> check, Action<TextEditWindow> before = null) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(text);
        window.Shortcut.AddRedactions(words);
        window = TextEditWindow.ForNote(window.Shortcut);
        before?.Invoke(window);
        Func<Window, bool?> old = MDSHO.Helpers.ModalClickFeedback.ShowDialogCore;
        // The list of redacted words is modal; here it must not block.
        MDSHO.Helpers.ModalClickFeedback.ShowDialogCore = w => {
          w.Show();
          return null;
        };
        try {
          LiveHighlightTests.Shown(window, () => check(window, Assert.IsType<AvalonNoteEditor>(window.Editor)));
        } finally {
          MDSHO.Helpers.ModalClickFeedback.ShowDialogCore = old;
        }
      });
    }

    private static void Type(INoteEditor editor, string text) {
      foreach (char c in text) {
        RawKeys.Type(editor.InputElement, c.ToString());
      }
    }

    [Fact]
    public void Every_place_shows_a_bar_in_place_of_the_word_and_the_text_stays() {
      InNote(Text, "falcon\nAnna Keller", (window, editor) => {
        Assert.Equal("Project ▬ - call notes\nContact: ▬, 555 0142\n▬ starts in March\n", Drawn(editor));
        Assert.Equal(Text, editor.Text);
        window.SaveNoteNow();
        Assert.Equal(Text, DataStore.Shortcuts.Get(window.Shortcut.ID).NoteText);
      });
    }

    [Fact]
    public void The_word_is_never_laid_out_when_opening_scrolling_typing_undoing_or_setting_the_text() {
      string text = string.Join("\r\n", Enumerable.Range(1, 300).Select(i => i + " Falcon and Anna Keller"));
      List<string> seen = new List<string>();
      InNote(text, "Falcon\nAnna Keller", (window, editor) => {
        Assert.Contains("▬", seen[0]);
        editor.ScrollToEnd();
        WpfAppHost.Pump();
        editor.Select(0, 0);
        Type(editor, "Hi ");
        editor.Undo();
        WpfAppHost.Pump();
        editor.SelectAll();
        editor.SelectedText = "x";
        WpfAppHost.Pump();
        editor.Undo();
        WpfAppHost.Pump();
        editor.WrapText = !editor.WrapText;
        editor.FontSize += 4;
        WpfAppHost.Pump();
        editor.Text = "FALCON " + text;
        WpfAppHost.Pump();
        Assert.True(seen.Count > 8);
        Assert.All(seen, s => Assert.DoesNotContain("falcon", s, StringComparison.OrdinalIgnoreCase));
        Assert.All(seen, s => Assert.DoesNotContain("keller", s, StringComparison.OrdinalIgnoreCase));
      }, window => View(window.Editor).VisualLinesChanged += (s, e) => seen.Add(Drawn(window.Editor)));
    }

    [Fact]
    public void Typing_the_word_covers_it_with_its_last_letter_and_the_caret_stays_behind_it() {
      InNote("", "Falcon", (window, editor) => {
        Type(editor, "Falco");
        Assert.Equal("Falco\n", Drawn(editor));
        Type(editor, "n");
        Assert.Equal("▬\n", Drawn(editor));
        Assert.Equal(6, editor.CaretIndex);
        Type(editor, " ok");
        Assert.Equal("Falcon ok", editor.Text);
        Assert.Equal("▬ ok\n", Drawn(editor));
      });
    }

    [Fact]
    public void A_word_completed_from_the_middle_leaves_the_caret_outside_the_bar() {
      InNote("Falxcon", "Falcon", (window, editor) => {
        editor.Select(3, 0);
        RawKeys.Press(editor.InputElement, Key.Delete);
        Assert.Equal("▬\n", Drawn(editor));
        Assert.Equal(6, editor.CaretIndex);
        Type(editor, "!");
        Assert.Equal("Falcon!", editor.Text);
      });
    }

    [Fact]
    public void A_bar_is_one_block_for_the_arrows_backspace_delete_and_undo() {
      InNote("a Falcon b", "Falcon", (window, editor) => {
        editor.Select(2, 0);
        RawKeys.Press(editor.InputElement, Key.Right);
        Assert.Equal(8, editor.CaretIndex);
        RawKeys.Press(editor.InputElement, Key.Left);
        Assert.Equal(2, editor.CaretIndex);
        RawKeys.Press(editor.InputElement, Key.Right, ModifierKeys.Shift);
        Assert.Equal("Falcon", editor.SelectedText);
        editor.Select(8, 0);
        RawKeys.Press(editor.InputElement, Key.Back);
        Assert.Equal("a  b", editor.Text);
        editor.Undo();
        WpfAppHost.Pump();
        Assert.Equal("a ▬ b\n", Drawn(editor));
        editor.Select(2, 0);
        RawKeys.Press(editor.InputElement, Key.Delete);
        Assert.Equal("a  b", editor.Text);
      });
    }

    [Fact]
    public void The_word_keys_and_a_selection_take_a_bar_of_two_words_whole() {
      InNote("a Anna Keller b", "Anna Keller", (window, editor) => {
        editor.Select(2, 0);
        RawKeys.Press(editor.InputElement, Key.Right, ModifierKeys.Control);
        Assert.Equal(13, editor.CaretIndex);
        RawKeys.Press(editor.InputElement, Key.Left, ModifierKeys.Control);
        Assert.Equal(2, editor.CaretIndex);
        RawKeys.Press(editor.InputElement, Key.Right, ModifierKeys.Control | ModifierKeys.Shift);
        Assert.Equal("Anna Keller", editor.SelectedText);
        // The word a double click finds in the middle of the bar.
        editor.Select(7, 6);
        Assert.Equal("Anna Keller", editor.SelectedText);
        editor.Select(5, 0);
        Assert.Equal(13, editor.CaretIndex);
        editor.Select(2, 0);
        RawKeys.Press(editor.InputElement, Key.Delete, ModifierKeys.Control);
        Assert.DoesNotContain("Keller", editor.Text);
      });
    }

    [Fact]
    public void Overlapping_words_make_one_bar_and_a_word_in_a_longer_word_is_covered_too() {
      InNote("Anna Keller, Annabel", "Anna\nAnna Keller", (window, editor) => Assert.Equal("▬, ▬bel\n", Drawn(editor)));
    }

    [Fact]
    public void Bars_sit_next_to_pictures_and_in_wrapped_lines() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        string image = NoteImageEditorTests.Image(20, 20);
        window.Shortcut.SaveNoteText("Falcon" + image + "Falcon\r\n" + string.Concat(Enumerable.Repeat("and Falcon ", 60)));
        window.Shortcut.AddRedactions("Falcon");
        window = TextEditWindow.ForNote(window.Shortcut);
        LiveHighlightTests.Shown(window, () => {
          window.Editor.WrapText = true;
          WpfAppHost.Pump();
          Assert.Single(NoteImageEditorTests.Images(window.Editor));
          Assert.Equal(62, Bars(window.Editor).Length);
          Assert.True(window.Editor.LineCount > 5);
          Assert.DoesNotContain("Falcon", Drawn(window.Editor));
          // A bar moves to the next row whole: no row is wider than the text.
          VisualLine line = View(window.Editor).VisualLines[1];
          Assert.All(line.TextLines, row => Assert.True(row.Width <= View(window.Editor).ActualWidth));
        });
      });
    }

    [Fact]
    public void Bars_have_the_text_colour_and_one_length_or_the_length_of_their_word() {
      InNote("ab, Anna Keller", "ab\nAnna Keller", (window, editor) => {
        double letter = editor.GetRectFromCharacterIndex(3).X - editor.GetRectFromCharacterIndex(2).X;
        RedactionBar[] bars = Bars(editor);
        Assert.All(bars, b => Assert.Equal(8 * letter, b.Width, 1));
        Assert.All(bars, b => Assert.Equal(((SolidColorBrush)editor.Foreground).Color, ((SolidColorBrush)b.Fill).Color));
        double row = View(editor).DefaultLineHeight;
        Assert.All(bars, b => Assert.InRange(b.Height, row * 0.8, row));
        editor.SameLengthBars = false;
        WpfAppHost.Pump();
        bars = Bars(editor);
        Assert.Equal(2 * letter, bars[0].Width, 1);
        Assert.Equal(11 * letter, bars[1].Width, 1);
        window.Shortcut.NoteColors.TextColor = "#FF102030";
        WpfAppHost.Pump();
        Assert.All(Bars(editor), b => Assert.Equal(Color.FromRgb(0x10, 0x20, 0x30), ((SolidColorBrush)b.Fill).Color));
      });
    }

    [Fact]
    public void Bars_do_not_change_the_height_of_a_row() {
      InNote("Falcon\r\nplain\r\nx Falcon", "Falcon", (window, editor) => {
        double[] tops = new[] { 0, 8, 15 }.Select(i => editor.GetRectFromCharacterIndex(i).Top).ToArray();
        Assert.Equal(tops[1] - tops[0], tops[2] - tops[1], 3);
      });
    }

    [Fact]
    public void A_bar_in_the_selection_is_thinner_so_the_blue_shows_around_it() {
      InNote("a Falcon b Falcon", "Falcon", (window, editor) => {
        double full = Bars(editor)[0].Height;
        editor.Focus();
        editor.Select(0, 9);
        WpfAppHost.Pump();
        RedactionBar[] bars = Bars(editor);
        Assert.True(bars[0].IsSelected);
        Assert.InRange(bars[0].Height, full * 0.5, full * 0.75);
        Assert.False(bars[1].IsSelected);
        Assert.Equal(full, bars[1].Height, 3);
      });
    }

    [Fact]
    public void A_bar_wider_than_the_window_is_cut_to_the_row_when_the_text_wraps() {
      string word = string.Concat(Enumerable.Repeat("long", 60));
      InNote("x " + word + " y", word, (window, editor) => {
        editor.SameLengthBars = false;
        editor.WrapText = true;
        WpfAppHost.Pump();
        Assert.InRange(Assert.Single(Bars(editor)).Width, 100, View(editor).ActualWidth);
      });
    }

    [Fact]
    public void A_note_with_very_many_bars_shows_them_all_covered() {
      InNote(string.Concat(Enumerable.Repeat("Falcon x ", 2000)), "Falcon", (window, editor) => {
        editor.WrapText = true;
        WpfAppHost.Pump();
        Assert.Equal(2000, Bars(editor).Length);
        Assert.DoesNotContain("Falcon", Drawn(editor));
      });
    }

    [Fact]
    public void Showing_the_words_and_covering_them_again_changes_every_place() {
      InNote(Text, "Falcon", (window, editor) => {
        editor.ShowRedacted = true;
        WpfAppHost.Pump();
        Assert.Empty(Bars(editor));
        editor.Select(3, 2);
        Assert.Equal("je", editor.SelectedText);
        // The caret inside a word that gets covered moves behind it.
        editor.Select(10, 0);
        editor.ShowRedacted = false;
        WpfAppHost.Pump();
        Assert.Equal(2, Bars(editor).Length);
        Assert.Equal(14, editor.CaretIndex);
      });
    }

    [Fact]
    public void Text_history_puts_a_text_back_covered() {
      InNote("Falcon one", "Falcon", (window, editor) => {
        editor.SelectAll();
        RawKeys.Press(editor.InputElement, Key.Delete);
        HistoryEntry kept = window.Shortcut.History(HistoryFields.Text).First();
        Assert.Equal("Falcon one", kept.Text);
        window.PickHistory(kept);
        WpfAppHost.Pump();
        Assert.Equal("▬ one\n", Drawn(editor));
      });
    }

    [Fact]
    public void A_word_added_to_the_note_is_covered_in_its_open_window_at_once() {
      InNote(Text, "Falcon", (window, editor) => {
        window.Shortcut.AddRedactions("555 0142");
        WpfAppHost.Pump();
        Assert.Equal(3, Bars(editor).Length);
        window.Shortcut.ClearRedactions();
        WpfAppHost.Pump();
        Assert.Empty(Bars(editor));
      });
    }

    [Fact]
    public void Copy_and_cut_give_the_real_words() {
      InNote("a Falcon b", "Falcon", (window, editor) => {
        IDataObject copied = null;
        editor.ClipboardTarget = data => copied = data;
        editor.SelectAll();
        ApplicationCommands.Copy.Execute(null, editor.InputElement);
        Assert.Equal("a Falcon b", copied.GetData(DataFormats.UnicodeText));
        editor.Select(2, 6);
        ApplicationCommands.Cut.Execute(null, editor.InputElement);
        Assert.Equal("Falcon", copied.GetData(DataFormats.UnicodeText));
        Assert.Equal("a  b", editor.Text);
      });
    }

    [Fact]
    public void Typing_in_a_long_note_stays_as_fast_with_redacted_words() {
      string text = string.Join("\r\n", Enumerable.Range(1, 20000).Select(i => "Line " + i + ": Falcon meets Anna Keller about the plan"));
      double Time(string words) {
        double best = double.MaxValue;
        InNote(text, words, (window, editor) => {
          editor.Select(10, 0);
          for (int round = 0; round < 5; round++) {
            Stopwatch watch = Stopwatch.StartNew();
            Type(editor, "abcdefgh");
            best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
          }
        });
        return best;
      }
      double plain = Time("");
      double redacted = Time(string.Join("\n", Enumerable.Range(0, 30).Select(i => "Word" + i).Append("Falcon").Append("Anna Keller")));
      Assert.True(redacted < plain * 1.5 + 40, "8 letters: " + plain + " ms without, " + redacted + " ms with redacted words");
    }
  }
}
