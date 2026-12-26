using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Editors;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Redacting from a note's menus, showing the words for a while, and what covers them again: another window, minimising
  /// or closing. The note, its list of words and the dialogs opened from them count as one.
  /// </summary>
  public class RedactionMenuTests {
    private const string Text = "Project Falcon - call notes\r\nContact: Anna Keller, 555 0142\r\nFalcon starts in March";

    private static MenuItem Item(ContextMenu menu, string tag) => menu.Items.OfType<MenuItem>().SingleOrDefault(i => (string)i.Tag == tag);

    private static string[] Tags(ContextMenu menu) => menu.Items.Cast<object>().Select(i => i is MenuItem m ? (string)m.Tag : "-").ToArray();

    private static void Click(MenuItem item) {
      item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
      WpfAppHost.Pump();
    }

    // Answers every question, and gives what was asked.
    internal static List<string> Asked(bool answer, Action body) {
      List<string> asked = new List<string>();
      Func<string, string, bool> old = Dialogs.Confirm;
      Dialogs.Confirm = (message, caption) => {
        asked.Add(caption + "|" + message);
        return answer;
      };
      try {
        body();
      } finally {
        Dialogs.Confirm = old;
      }
      return asked;
    }

    private static string[] Words(TextEditWindow window) => NoteRedactions.Parse(DataStore.Shortcuts.Get(window.Shortcut.ID).NoteRedactions).ToArray();

    [Fact]
    public void Redact_selected_text_covers_every_place_and_is_saved() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        editor.Select(8, 6);
        ContextMenu menu = window.BuildTextMenu();
        Assert.Equal(new[] { "HighlightTitle", "HighlightRow", "-", "Redact", "RedactedWords", "-", "Cut", "Copy", "Paste" }, Tags(menu));
        MenuItem redact = Item(menu, "Redact");
        Assert.Equal("Redact selected text", redact.Header);
        TextBlock icon = Assert.IsType<TextBlock>(redact.Icon);
        Assert.Equal("▬", icon.Text);
        Assert.Equal("Segoe UI Symbol", icon.FontFamily.Source);
        Assert.Equal("Redacted words...", Item(menu, "RedactedWords").Header);
        Click(redact);
        Assert.Equal(new[] { "Falcon" }, Words(window));
        Assert.Equal(2, RedactionBarTests.Bars(editor).Length);
      });
    }

    [Fact]
    public void Redact_needs_a_selection_with_two_letters() {
      RedactionBarTests.InNote("a b Falcon", "", (window, editor) => {
        editor.Select(0, 1);
        Assert.False(Item(window.BuildTextMenu(), "Redact").IsEnabled);
        editor.Select(0, 0);
        Assert.False(Item(window.BuildTextMenu(), "Redact").IsEnabled);
        editor.Select(4, 6);
        Assert.True(Item(window.BuildTextMenu(), "Redact").IsEnabled);
      });
    }

    [Fact]
    public void On_a_bar_the_menu_removes_the_redaction_after_asking_without_the_word() {
      RedactionBarTests.InNote(Text, "Falcon\nAnna Keller", (window, editor) => {
        editor.Select(14, 0);
        ContextMenu menu = window.BuildTextMenu();
        Assert.Null(Item(menu, "Redact"));
        MenuItem remove = Item(menu, "RemoveRedaction");
        Assert.Equal("Remove redaction", remove.Header);
        List<string> asked = Asked(false, () => Click(remove));
        Assert.Equal("Remove redaction|Remove this redaction?\r\nThe word will show in 2 places in the note.", Assert.Single(asked).Replace(Environment.NewLine, "\r\n"));
        Assert.Equal(new[] { "Falcon", "Anna Keller" }, Words(window));
        Asked(true, () => Click(Item(window.BuildTextMenu(), "RemoveRedaction")));
        Assert.Equal(new[] { "Anna Keller" }, Words(window));
      });
    }

    [Fact]
    public void The_menu_knows_the_bar_that_was_right_clicked_and_not_the_one_beside_it() {
      RedactionBarTests.InNote("xx Falcon, yy", "Falcon", (window, editor) => {
        window.TextMenuAt = 3;
        Assert.NotNull(Item(window.BuildTextMenu(), "RemoveRedaction"));
        // The comma right after the bar: the caret is at the bar's end too.
        editor.Select(9, 0);
        window.TextMenuAt = 9;
        Assert.Null(Item(window.BuildTextMenu(), "RemoveRedaction"));
      });
    }

    [Fact]
    public void Where_words_overlap_only_the_longest_one_is_removed() {
      RedactionBarTests.InNote("Anna Keller and Anna", "Anna\nAnna Keller", (window, editor) => {
        editor.Select(0, 0);
        List<string> asked = Asked(true, () => Click(Item(window.BuildTextMenu(), "RemoveRedaction")));
        Assert.EndsWith("The word will show in 1 place in the note.", Assert.Single(asked));
        Assert.Equal(new[] { "Anna" }, Words(window));
        Assert.Equal("▬ Keller and ▬\n", RedactionBarTests.Drawn(editor));
      });
    }

    [Fact]
    public void Showing_and_hiding_from_the_menus() {
      RedactionBarTests.InNote(Text, "Falcon", (window, editor) => {
        Assert.Null(Item(window.BuildTextMenu(), "HideRedacted"));
        MenuItem show = Item(window.BuildTitleMenu(), "ShowRedacted");
        Assert.Equal("Show redacted words", show.Header);
        Assert.False(show.IsChecked);
        window.Activate();
        Click(show);
        Assert.True(window.IsShowingRedacted);
        Assert.Empty(RedactionBarTests.Bars(editor));
        Assert.True(Item(window.BuildTitleMenu(), "ShowRedacted").IsChecked);
        Assert.Equal(new[] { "HighlightTitle", "HighlightRow", "-", "Redact", "HideRedacted", "RedactedWords", "-", "Cut", "Copy", "Paste" },
          Tags(window.BuildTextMenu()).Select(t => t == "RemoveRedaction" ? "Redact" : t).ToArray());
        // Shown words need no question.
        editor.Select(8, 6);
        Assert.Empty(Asked(true, () => Click(Item(window.BuildTextMenu(), "RemoveRedaction"))));
        Assert.Empty(Words(window));
        Assert.False(window.IsShowingRedacted);
        window.Shortcut.AddRedactions("Falcon");
        window.ToggleShowRedacted();
        Click(Item(window.BuildTextMenu(), "HideRedacted"));
        Assert.False(window.IsShowingRedacted);
        Assert.Equal(2, RedactionBarTests.Bars(editor).Length);
      });
    }

    [Fact]
    public void The_title_menu_has_a_redaction_group() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        ContextMenu menu = window.BuildTitleMenu();
        string[] tags = Tags(menu);
        Assert.Equal(new[] { "ClearHighlights", "-", "RedactionTitle", "ShowRedacted", "SameLengthBars", "RedactedWords", "-", "Close" }, tags.Skip(tags.Length - 8).ToArray());
        MenuItem title = Item(menu, "RedactionTitle");
        Assert.Equal("Redaction", title.Header);
        Assert.False(title.IsEnabled || title.Focusable);
        Assert.False(Item(menu, "ShowRedacted").IsEnabled);
        MenuItem same = Item(menu, "SameLengthBars");
        Assert.Equal("All bars the same length", same.Header);
        Assert.True(same.IsChecked);
        Click(same);
        Assert.Equal(0, DataStore.Shortcuts.Get(window.Shortcut.ID).NoteSameLengthBars);
        Assert.False(editor.SameLengthBars);
        Assert.False(Item(window.BuildTitleMenu(), "SameLengthBars").IsChecked);
        MenuItem words = Item(menu, "RedactedWords");
        Assert.Equal("Redacted words...", words.Header);
        Assert.Equal("▬", ((TextBlock)words.Icon).Text);
      });
    }

    [Theory]
    [InlineData("comment")]
    [InlineData("snippet")]
    public void Comments_and_snippets_have_no_redaction(string kind) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, kind);
        LiveHighlightTests.Shown(window, () => {
          Assert.Null(Item(window.BuildTitleMenu(), "RedactionTitle"));
          window.OpenRedactedWords();
          Assert.Null(window.WordsWindow);
        });
      });
    }

    // ---- What covers the words again ----

    private const int WM_ACTIVATE = 0x0006;

    private static void Leaves(Window from, IntPtr to) {
      SendMessage(new WindowInteropHelper(from).Handle, WM_ACTIVATE, IntPtr.Zero, to);
      WpfAppHost.Pump();
    }

    [Fact]
    public void Going_to_another_window_covers_the_words_but_not_to_the_list_or_a_dialog_of_it() {
      RedactionBarTests.InNote(Text, "Falcon", (window, editor) => {
        window.ToggleShowRedacted();
        window.OpenRedactedWords();
        Window list = window.WordsWindow;
        WpfAppHost.Pump();
        Assert.True(window.IsShowingRedacted);
        Leaves(window, new WindowInteropHelper(list).Handle);
        Leaves(list, new WindowInteropHelper(window).Handle);
        Assert.True(window.IsShowingRedacted);
        Window question = new Window { Owner = list, Left = -9000, Top = -9000, Width = 100, Height = 100, WindowStyle = WindowStyle.None };
        question.Show();
        Leaves(list, new WindowInteropHelper(question).Handle);
        Assert.True(window.IsShowingRedacted);
        question.Close();
        WpfAppHost.Pump();
        Window other = new Window { Left = -9000, Top = -9000, Width = 100, Height = 100, WindowStyle = WindowStyle.None };
        other.Show();
        try {
          if (!window.IsShowingRedacted) {
            window.ToggleShowRedacted();
          }
          Leaves(list, new WindowInteropHelper(other).Handle);
          Assert.False(window.IsShowingRedacted);
          window.ToggleShowRedacted();
          Leaves(window, new WindowInteropHelper(other).Handle);
          Assert.False(window.IsShowingRedacted);
          // Another program: Windows doesn't say which window.
          window.ToggleShowRedacted();
          Leaves(window, IntPtr.Zero);
          Assert.False(window.IsShowingRedacted);
          Assert.Equal(2, RedactionBarTests.Bars(editor).Length);
        } finally {
          other.Close();
        }
      });
    }

    [Fact]
    public void Another_program_in_front_covers_the_words_whatever_dialog_is_open() {
      RedactionBarTests.InNote(Text, "Falcon", (window, editor) => {
        window.ToggleShowRedacted();
        TextEditWindow.CoverAllRedacted();
        Assert.False(window.IsShowingRedacted);
      });
    }

    [Fact]
    public void Minimising_covers_the_words_and_a_note_always_opens_covered() {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        window.Shortcut.SaveNoteText(Text);
        window.Shortcut.AddRedactions("Falcon");
        window = TextEditWindow.ForNote(window.Shortcut);
        LiveHighlightTests.Shown(window, () => {
          window.ToggleShowRedacted();
          window.WindowState = WindowState.Minimized;
          WpfAppHost.Pump();
          Assert.False(window.IsShowingRedacted);
          window.WindowState = WindowState.Normal;
          WpfAppHost.Pump();
          window.ToggleShowRedacted();
        });
        TextEditWindow again = TextEditWindow.ForNote(window.Shortcut);
        LiveHighlightTests.Shown(again, () => {
          Assert.False(again.IsShowingRedacted);
          Assert.Equal(2, RedactionBarTests.Bars(again.Editor).Length);
        });
      });
    }

    // ---- Highlights and marks ----

    [Fact]
    public void The_match_count_the_grey_marks_and_saved_colours_leave_covered_words_out() {
      RedactionBarTests.InNote("Falcon art, Falcon art, art", "Falcon", (window, editor) => {
        window.Shortcut.SaveNoteHighlights(MDSHO.Common.NoteHighlights.With("", "Falcon", "Yellow"));
        editor.Select(0, 6);
        WpfAppHost.Pump();
        Assert.Empty(window.LiveMatches);
        Assert.Equal("", LiveHighlightTests.Named<TextBlock>(window, "TextMatchCount").Text);
        Canvas layer = LiveHighlightTests.Named<Canvas>(window, "HighlightLayer");
        Assert.Empty(layer.Children);
        editor.Select(7, 3);
        WpfAppHost.Pump();
        Assert.Equal(2, window.LiveMatches.Count);
        window.ToggleShowRedacted();
        WpfAppHost.Pump();
        Assert.Equal(4, layer.Children.Count);
      });
    }

    [Fact]
    public void A_saved_colour_around_a_covered_word_stops_at_the_bar() {
      RedactionBarTests.InNote("call Falcon now", "Falcon", (window, editor) => {
        window.Shortcut.SaveNoteHighlights(MDSHO.Common.NoteHighlights.With("", "call Falcon now", "Yellow"));
        WpfAppHost.Pump();
        Assert.Equal(2, LiveHighlightTests.Named<Canvas>(window, "HighlightLayer").Children.Count);
      });
    }

    [Fact]
    public void Paragraph_marks_do_not_show_the_spaces_of_a_covered_word() {
      RedactionBarTests.InNote("a Anna Keller b", "Anna Keller", (window, editor) => {
        window.Shortcut.SaveViewOptions(false, window.Shortcut.TextViewOptions with { ShowMarks = true });
        WpfAppHost.Pump();
        Assert.Equal(new[] { 1, 13 }, window.ParagraphMarks.Select(m => m.Index).Where(i => i < 15).ToArray());
      });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_frame_is_whole_also_at_the_start_of_a_line_and_on_the_first_line(bool solid) {
      RedactionBarTests.InNote("Falcon starts in March.", "Falcon", (window, editor) => {
        if (solid) {
          window.OpenRedactedWords(); // the list has the keyboard while its rows are pointed at
          WpfAppHost.Pump();
          window.FrameWord("Falcon");
        } else {
          window.ToggleShowRedacted();
        }
        WpfAppHost.Pump();
        FrameworkElement element = editor.Element;
        System.Windows.Media.Imaging.RenderTargetBitmap picture = new System.Windows.Media.Imaging.RenderTargetBitmap(
          (int)element.ActualWidth, (int)element.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        picture.Render(element);
        Rect start = editor.GetRectFromCharacterIndex(0), after = editor.GetRectFromCharacterIndex(6);
        int left = (int)start.X, right = (int)after.X, top = (int)start.Y, bottom = (int)start.Bottom;
        int most = solid ? bottom - top - 6 : (bottom - top) / 3;
        Assert.InRange(Blue(picture, left - 3, left + 2, top + 2, bottom - 2, rows: true), most, 99);
        Assert.InRange(Blue(picture, right - 2, right + 4, top + 2, bottom - 2, rows: true), most, 99);
        int across = solid ? right - left - 6 : (right - left) / 3;
        Assert.InRange(Blue(picture, left + 2, right - 2, top - 3, top + 2, rows: false), across, 999);
        Assert.InRange(Blue(picture, left + 2, right - 2, bottom - 3, bottom + 3, rows: false), across, 999);
      });
    }

    // How many rows (or columns) of an area have the blue of the frames.
    private static int Blue(System.Windows.Media.Imaging.BitmapSource picture, int x1, int x2, int y1, int y2, bool rows) {
      System.Collections.Generic.HashSet<int> found = new System.Collections.Generic.HashSet<int>();
      byte[] pixel = new byte[4];
      for (int y = Math.Max(0, y1); y <= y2; y++) {
        for (int x = Math.Max(0, x1); x <= x2; x++) {
          picture.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
          if (pixel[0] - pixel[2] > 100) {
            found.Add(rows ? y : x);
          }
        }
      }
      return found.Count;
    }

    [Fact]
    public void Uncovered_words_have_dashed_frames_and_the_word_under_the_mouse_in_the_list_a_solid_one() {
      RedactionBarTests.InNote(Text, "Falcon\nAnna Keller", (window, editor) => {
        Assert.Empty(editor.Frames);
        editor.FramedWord = "Falcon";
        Assert.Equal(new[] { (8, 6, false), (61, 6, false) }, editor.Frames.ToArray());
        editor.FramedWord = null;
        window.ToggleShowRedacted();
        Assert.Equal(new[] { (8, 6, true), (38, 11, true), (61, 6, true) }, editor.Frames.ToArray());
      });
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
  }
}
