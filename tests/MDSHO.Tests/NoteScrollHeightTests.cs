using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;
using MDSHO.Core;
using MDSHO.Editors;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A wrapped note's scroll bar is as steady as a text box's: the height of the whole text is known without having
  /// scrolled through it, so the thumb keeps its size, dragging it is proportional and a place always shows the same text.
  /// </summary>
  public class NoteScrollHeightTests {

    // Lines from one word to several rows long.
    private static string Lines(int count) {
      return string.Join(Environment.NewLine,
        Enumerable.Range(1, count).Select(i => "Line " + i + " " + string.Concat(Enumerable.Repeat("word ", i % 7 * 8))));
    }

    private static void Click(TextEditWindow window, string name) {
      Button button = LiveHighlightTests.Named<Button>(window, name);
      button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, button));
      WpfAppHost.Pump();
    }

    // A note that opens with Wrap on, as a stored one does.
    private static void InWrappedNote(string text, bool marks, Action<TextEditWindow, INoteEditor, TextEditor> check) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(text);
        window.Shortcut.SaveViewOptions(false, new TextViewOptions(true, false, false, false, marks));
        window = TextEditWindow.ForNote(window.Shortcut);
        Button wrap = LiveHighlightTests.Named<Button>(window, "ButtonWrap");
        wrap.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, wrap));
        LiveHighlightTests.Shown(window, () => {
          Assert.True(window.IsWrapText);
          check(window, window.Editor, (TextEditor)window.Editor.Element);
        });
      });
    }

    private static void ScrollTo(INoteEditor editor, double offset) {
      editor.ScrollToVerticalOffset(offset);
      WpfAppHost.Pump();
    }

    // Shows every part of the note once, then checks the height never moved from what it was before.
    private static void AssertHeightHoldsWhileScrolling(INoteEditor editor, TextEditor box) {
      double before = box.ExtentHeight;
      for (double offset = 0; offset < box.ExtentHeight; offset += box.ViewportHeight * 0.8) {
        ScrollTo(editor, offset);
        Assert.InRange(box.ExtentHeight, before - 1, before + 1);
      }
      ScrollTo(editor, box.ExtentHeight);
      Assert.InRange(box.ExtentHeight, before - 1, before + 1);
      Assert.Equal(editor.Text.Length, editor.VisibleRange().End);
    }

    [Theory]
    [InlineData(800, false)]
    [InlineData(800, true)]
    [InlineData(200, false)]
    [InlineData(200, true)]
    public void A_wrapped_note_knows_its_height_when_it_opens(int lines, bool marks) {
      InWrappedNote(Lines(lines), marks, (window, editor, box) => AssertHeightHoldsWhileScrolling(editor, box));
    }

    [Fact]
    public void A_place_of_the_scroll_bar_always_shows_the_same_text() {
      InWrappedNote(Lines(800), false, (window, editor, box) => {
        ScrollTo(editor, 8000);
        int first = editor.VisibleRange().First;
        for (double offset = 0; offset < box.ExtentHeight; offset += box.ViewportHeight * 0.8) {
          ScrollTo(editor, offset);
        }
        ScrollTo(editor, 8000);
        Assert.Equal(first, editor.VisibleRange().First);
      });
    }

    [Fact]
    public void The_height_is_known_again_after_the_window_gets_narrower_or_wider() {
      InWrappedNote(Lines(700), false, (window, editor, box) => {
        double first = box.ExtentHeight;
        window.Width -= 180;
        WpfAppHost.Pump();
        Assert.True(box.ExtentHeight > first + 100, "Narrower: " + box.ExtentHeight + " after " + first);
        AssertHeightHoldsWhileScrolling(editor, box);
        ScrollTo(editor, 0);
        window.Width += 600;
        WpfAppHost.Pump();
        Assert.True(box.ExtentHeight < first - 100, "Wider: " + box.ExtentHeight + " after " + first);
        AssertHeightHoldsWhileScrolling(editor, box);
      });
    }

    [Fact]
    public void The_height_is_known_again_after_the_text_size_changes() {
      InWrappedNote(Lines(700), false, (window, editor, box) => {
        ScrollTo(editor, 0);
        editor.FontSize *= 1.5;
        WpfAppHost.Pump();
        AssertHeightHoldsWhileScrolling(editor, box);
      });
    }

    [Fact]
    public void The_height_is_known_again_after_wrap_is_turned_off() {
      InWrappedNote(Lines(700), false, (window, editor, box) => {
        ScrollTo(editor, 0);
        Click(window, "ButtonWrap");
        Assert.False(window.IsWrapText);
        AssertHeightHoldsWhileScrolling(editor, box);
      });
    }

    // As when sync brings a change, or an undo works far from what is on screen.
    [Fact]
    public void Text_changed_off_screen_counts_at_once() {
      InWrappedNote(Lines(700), false, (window, editor, box) => {
        editor.Select(0, 0);
        WpfAppHost.Pump();
        string text = editor.Text;
        int far = text.IndexOf("Line 500 ", StringComparison.Ordinal);
        int farther = text.IndexOf("Line 600 ", StringComparison.Ordinal);
        // A hundred wrapped lines become short ones, without the view going there.
        editor.Text = text.Substring(0, far) + string.Concat(Enumerable.Repeat("short" + Environment.NewLine, 100)) + text.Substring(farther);
        WpfAppHost.Pump();
        AssertHeightHoldsWhileScrolling(editor, box);
      });
    }

    // Long enough that its height takes several turns to work out.
    [Fact]
    public void A_very_long_note_opens_at_its_end_and_keeps_its_place_while_the_height_is_worked_out() {
      InWrappedNote(Lines(6000), false, (window, editor, box) => {
        Assert.Equal(editor.Text.Length, editor.CaretIndex);
        Assert.Equal(editor.Text.Length, editor.VisibleRange().End);
        ScrollTo(editor, box.ExtentHeight / 2);
        int line = LineAt(editor.Text, editor.VisibleRange().First);
        window.Width -= 120;
        WpfAppHost.Pump();
        Assert.InRange(LineAt(editor.Text, editor.VisibleRange().First), line - 1, line + 1);
        AssertHeightHoldsWhileScrolling(editor, box);
      });
    }

    private static int LineAt(string text, int index) => text.Take(index).Count(c => c == '\n') + 1;
  }
}
