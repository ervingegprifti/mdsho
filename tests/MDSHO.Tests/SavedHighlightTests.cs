using System;
using System.Linq;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MDSHO.Common;
using MDSHO.Data;
using MDSHO.Helpers;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Saved colour highlights in the Note window: the text's right-click menu has a row of seven colours and an empty box
  /// that removes a highlight. A saved term colours every match, also after the text changes. Comments and snippets keep the plain menu.
  /// </summary>
  public class SavedHighlightTests {

    private const string Text = "Pay the gas bill\r\nBook the dentist\r\nPay rent on Friday";

    private static Rectangle[] SavedShapes(TextEditWindow window) {
      return LiveHighlightTests.Named<Canvas>(window, "HighlightLayer").Children.OfType<Rectangle>().Where(r => (string)r.Tag == TextHighlighter.SavedTag).ToArray();
    }

    private static MenuItem Item(ContextMenu menu, string tag) {
      return menu.Items.OfType<MenuItem>().Single(i => (string)i.Tag == tag);
    }

    // The colour boxes in one row under the title; the first, empty one ("RemoveHighlight") removes a highlight.
    private static Button[] Boxes(ContextMenu menu) {
      return ((Panel)Item(menu, "HighlightRow").Header).Children.OfType<Button>().ToArray();
    }

    private static Button Box(ContextMenu menu, string tag) {
      return Boxes(menu).Single(b => (string)b.Tag == tag);
    }

    [Fact]
    public void The_note_text_menu_has_cut_copy_paste_and_a_row_of_colours() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = Text;
          editor.Select(48, 6);
          ContextMenu menu = window.BuildTextMenu();
          // The colours sit in one row right under a grey title that says what they do; the empty box comes first.
          Assert.Equal(new[] { "Cut", "Copy", "Paste", "", "HighlightTitle", "HighlightRow" },
            menu.Items.Cast<object>().Select(i => i is MenuItem m ? (string)m.Tag : "").ToArray());
          MenuItem title = Item(menu, "HighlightTitle");
          Assert.Equal("Highlight selected text", title.Header);
          Assert.False(title.IsEnabled);
          Assert.False(title.Focusable);
          Assert.Equal(new[] { "RemoveHighlight", "Yellow", "Orange", "Pink", "Green", "Galazio", "Blue", "Purple" }, Boxes(menu).Select(b => (string)b.Tag).ToArray());
          Assert.Equal("Remove highlight", Box(menu, "RemoveHighlight").ToolTip);
          foreach (string color in HighlightColors.All) {
            Assert.True(Box(menu, color).IsEnabled);
            Assert.False(ColorRow.GetIsCurrent(Box(menu, color)));
            Assert.Equal(color, Box(menu, color).ToolTip);
          }
          // "Friday" has no saved colour.
          Assert.False(Box(menu, "RemoveHighlight").IsEnabled);
          Assert.Equal(ApplicationCommands.Cut, Item(menu, "Cut").Command);
          Assert.Same(editor, Item(menu, "Cut").CommandTarget);
        });
      });
    }

    [Fact]
    public void Galazio_is_a_see_through_blue_green_with_the_exact_value() {
      Color galazio = TextHighlighter.SavedColor("Galazio");
      Assert.Equal(Color.FromArgb(0x70, 0x4D, 0xD0, 0xE1), galazio);
      Assert.Equal(Color.FromRgb(0x4D, 0xD0, 0xE1), TextHighlighter.SwatchColor("Galazio"));
      Assert.True(galazio.A > 0 && galazio.A < 0xFF, "Galazio should be see-through.");
      Assert.True(galazio.G > galazio.R && galazio.B > galazio.R, "Galazio should be blue-green.");
      Assert.All(HighlightColors.All.Where(c => c != "Galazio"), c => Assert.NotEqual(TextHighlighter.SavedColor(c), galazio));
      Assert.Equal(Colors.Transparent, TextHighlighter.SavedColor("Brown"));
    }

    [Fact]
    public void Highlight_needs_a_selection_of_at_least_two_letters() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = Text;
          editor.Select(0, 1);
          Assert.All(HighlightColors.All, c => Assert.False(Box(window.BuildTextMenu(), c).IsEnabled));
          editor.Select(3, 1);
          Assert.All(HighlightColors.All, c => Assert.False(Box(window.BuildTextMenu(), c).IsEnabled));
        });
      });
    }

    [Fact]
    public void Picking_a_colour_saves_the_term_apart_from_the_text_and_colours_every_match() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = Text;
          window.SaveNoteNow();
          editor.Select(0, 3);
          window.PickHighlight("Yellow");
          editor.Select(27, 7);
          window.PickHighlight("Green");
          WpfAppHost.Pump();
          string stored = DataStore.Shortcuts.Get(window.Shortcut.ID).NoteHighlights;
          Assert.Equal(new[] { ("Pay", "Yellow"), ("dentist", "Green") }, NoteHighlights.Parse(stored).Select(h => (h.Term, h.Color)).ToArray());
          Assert.Equal(Text, DataStore.Shortcuts.Get(window.Shortcut.ID).NoteText);
          Assert.Equal(new[] { (0, 3, "Yellow"), (36, 3, "Yellow"), (27, 7, "Green") }, window.SavedMatches.ToArray());
          Rectangle[] shapes = SavedShapes(window);
          Assert.Equal(3, shapes.Length);
          Color yellow = TextHighlighter.SavedColor("Yellow");
          Assert.Contains(shapes, s => ((SolidColorBrush)s.Fill).Color == yellow);
          // The current colour's box is outlined.
          editor.Select(0, 3);
          Assert.True(ColorRow.GetIsCurrent(Box(window.BuildTextMenu(), "Yellow")));
          Assert.False(ColorRow.GetIsCurrent(Box(window.BuildTextMenu(), "Green")));
          Assert.True(Box(window.BuildTextMenu(), "RemoveHighlight").IsEnabled);
        });
      });
    }

    [Fact]
    public void One_click_on_a_colour_box_highlights_the_selection_and_the_empty_box_removes_it() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = Text;
          editor.Select(27, 7);
          ((IInvokeProvider)new ButtonAutomationPeer(Box(window.BuildTextMenu(), "Purple")).GetPattern(PatternInterface.Invoke)).Invoke();
          WpfAppHost.Pump();
          Assert.Equal(new[] { ("dentist", "Purple") }, NoteHighlights.Parse(window.Shortcut.NoteHighlights).Select(h => (h.Term, h.Color)).ToArray());
          ((IInvokeProvider)new ButtonAutomationPeer(Box(window.BuildTextMenu(), "RemoveHighlight")).GetPattern(PatternInterface.Invoke)).Invoke();
          WpfAppHost.Pump();
          Assert.Empty(NoteHighlights.Parse(window.Shortcut.NoteHighlights));
        });
      });
    }

    [Fact]
    public void Saved_highlights_follow_the_text_as_it_changes() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = Text;
          editor.Select(0, 3);
          window.PickHighlight("Blue");
          editor.Text = "Today: " + Text + "\r\nprepay";
          WpfAppHost.Pump();
          Assert.Equal(new[] { (7, 3, "Blue"), (43, 3, "Blue"), (66, 3, "Blue") }, window.SavedMatches.ToArray());
          Assert.Equal(3, SavedShapes(window).Length);
        });
      });
    }

    [Fact]
    public void Remove_highlight_removes_the_term_under_the_caret() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = Text;
          editor.Select(0, 3);
          window.PickHighlight("Yellow");
          editor.Select(27, 7);
          window.PickHighlight("Green");
          // The caret inside "Pay" on the last line.
          editor.Select(37, 0);
          Assert.True(Box(window.BuildTextMenu(), "RemoveHighlight").IsEnabled);
          window.RemoveHighlight();
          WpfAppHost.Pump();
          Assert.Equal(new[] { "dentist" }, NoteHighlights.Parse(window.Shortcut.NoteHighlights).Select(h => h.Term).ToArray());
          Assert.Equal(new[] { (27, 7, "Green") }, window.SavedMatches.ToArray());
          Assert.Single(SavedShapes(window));
        });
      });
    }

    [Fact]
    public void A_long_highlight_measures_only_the_lines_on_screen_so_scrolling_stays_fast() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => {
          TextBox editor = LiveHighlightTests.Named<TextBox>(window, "TextComment");
          editor.Text = string.Join(Environment.NewLine, Enumerable.Range(1, 400).Select(i => "Line " + i + ": the quick brown fox jumps over the lazy dog"));
          editor.SelectAll();
          window.PickHighlight("Orange");
          WpfAppHost.Pump();
          foreach (double offset in new[] { 0.0, 3000.0 }) {
            editor.ScrollToVerticalOffset(offset);
            WpfAppHost.Pump();
            int lines = editor.GetLastVisibleLineIndex() - editor.GetFirstVisibleLineIndex() + 1;
            // One shape per line on screen, from two places per line, not two per letter of the whole note.
            Assert.Equal(lines, SavedShapes(window).Length);
            Assert.InRange(window.HighlightLookups, 1, 4 * lines);
            Assert.All(SavedShapes(window), s => Assert.True(s.Width > 100 && s.Height > 5));
          }
        });
      });
    }

    [Fact]
    public void A_reopened_note_shows_its_saved_highlights() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(Text);
        window.Shortcut.SaveNoteHighlights(NoteHighlights.With("", "dentist", "Orange"));
        TextEditWindow again = TextEditWindow.ForNote(window.Shortcut);
        LiveHighlightTests.Shown(again, () => {
          Assert.Equal(new[] { (27, 7, "Orange") }, again.SavedMatches.ToArray());
          Assert.Single(SavedShapes(again));
        });
      });
    }

    [Theory]
    [InlineData("comment")]
    [InlineData("snippet")]
    public void Comments_and_snippets_keep_the_plain_text_menu(string kind) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, kind);
        LiveHighlightTests.Shown(window, () => {
          Assert.Null(LiveHighlightTests.Named<TextBox>(window, "TextComment").ContextMenu);
          Assert.Null(window.BuildTextMenu());
          Assert.Empty(window.SavedMatches);
        });
      });
    }
  }
}
