using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A note with a paragraph of hundreds of wrapped rows: the editor remembers where the rows of a laid out line start,
  /// so asking for a place costs the same far down as at the top, and the places stay those AvalonEdit gives.
  /// </summary>
  public class NoteLongParagraphTests {

    private static readonly string Paragraph = string.Concat(Enumerable.Range(0, 1500).Select(i => i % 17 == 0 ? "tab\tbed " : "word" + (i % 9) + " "));

    private static void InWrappedNote(Action<TextEditWindow, INoteEditor> check) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText("first\r\n" + Paragraph + "\r\nlast");
        window = TextEditWindow.ForNote(window.Shortcut);
        Click(window, "ButtonWrap");
        LiveHighlightTests.Shown(window, () => check(window, window.Editor));
      });
    }

    private static void Click(TextEditWindow window, string name) {
      Button button = LiveHighlightTests.Named<Button>(window, name);
      button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, button));
      WpfAppHost.Pump();
    }

    // Compares the editor's rows and places with what AvalonEdit's own (slower) methods say about the paragraph.
    private static void AssertPlacesAreAvalonEdits(INoteEditor editor) {
      TextEditor box = (TextEditor)editor.Element;
      TextView view = box.TextArea.TextView;
      WpfAppHost.Pump();
      DocumentLine line = box.Document.GetLineByNumber(2);
      VisualLine visual = view.GetOrConstructVisualLine(line);
      Assert.True(visual.TextLines.Count > 50, "Rows: " + visual.TextLines.Count);
      int firstRow = editor.GetLineIndexFromCharacterIndex(line.Offset);
      for (int row = 0; row < visual.TextLines.Count; row++) {
        TextLine textLine = visual.TextLines[row];
        int start = line.Offset + visual.GetRelativeOffset(visual.GetTextLineVisualStartColumn(textLine));
        Assert.Equal(start, editor.GetCharacterIndexFromLineIndex(firstRow + row));
        Assert.Equal(firstRow + row, editor.GetLineIndexFromCharacterIndex(start));
        int end = row + 1 < visual.TextLines.Count
          ? line.Offset + visual.GetRelativeOffset(visual.GetTextLineVisualStartColumn(visual.TextLines[row + 1]))
          : line.Offset + line.TotalLength;
        Assert.Equal(end - start, editor.GetLineLength(firstRow + row));
        int middle = start + (end - start) / 2;
        int column = visual.GetVisualColumn(middle - line.Offset);
        Point there = view.TranslatePoint(new Point(
          visual.GetTextLineVisualXPosition(textLine, column) - view.ScrollOffset.X,
          visual.GetTextLineVisualYPosition(textLine, VisualYPosition.LineTop) - view.ScrollOffset.Y), editor.Element);
        Rect here = editor.GetRectFromCharacterIndex(middle);
        Assert.Equal(there.X, here.X, 3);
        Assert.Equal(there.Y, here.Y, 3);
        if (here.Y > 0 && here.Bottom < editor.Element.ActualHeight - 20) {
          Assert.Equal(middle, editor.GetCharacterIndexFromPoint(new Point(here.X + 1, here.Y + here.Height / 2), false));
        }
      }
    }

    [Fact]
    public void Rows_and_places_in_a_long_paragraph_are_those_of_AvalonEdit_after_every_kind_of_change() {
      InWrappedNote((window, editor) => {
        editor.Select(0, 0);
        editor.ScrollToHome();
        AssertPlacesAreAvalonEdits(editor);
        // Further down the paragraph.
        editor.ScrollToVerticalOffset(900);
        AssertPlacesAreAvalonEdits(editor);
        editor.Select(editor.Text.IndexOf("word3", StringComparison.Ordinal), 0);
        editor.SelectedText = "a few more words here and there ";
        AssertPlacesAreAvalonEdits(editor);
        window.Width -= 150;
        AssertPlacesAreAvalonEdits(editor);
        editor.FontSize += 3;
        AssertPlacesAreAvalonEdits(editor);
        Click(window, "ButtonWrap");
        Click(window, "ButtonWrap");
        AssertPlacesAreAvalonEdits(editor);
      });
    }

    [Fact]
    public void A_place_far_down_a_long_paragraph_costs_about_what_one_at_its_top_does() {
      InWrappedNote((window, editor) => {
        editor.Select(0, 0);
        editor.ScrollToHome();
        WpfAppHost.Pump();
        int top = editor.Text.IndexOf("word1", StringComparison.Ordinal);
        int bottom = editor.Text.LastIndexOf("word1", StringComparison.Ordinal);
        double Best(int index) {
          List<double> times = new List<double>();
          for (int run = 0; run < 7; run++) {
            Stopwatch time = Stopwatch.StartNew();
            for (int i = 0; i < 300; i++) {
              editor.GetRectFromCharacterIndex(index + i % 5);
            }
            times.Add(time.Elapsed.TotalMilliseconds);
          }
          return times.Min();
        }
        Best(top);
        double near = Best(top), far = Best(bottom);
        // Walking all rows for every question made the far one over a hundred times slower.
        Assert.True(far < near * 12 + 2, "300 places: " + near.ToString("0.00") + " ms at the top, " + far.ToString("0.00") + " ms at the end");
      });
    }
  }
}
