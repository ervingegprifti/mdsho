using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;
using MDSHO.Core;
using MDSHO.Data;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Redacted words...: the list of a note's redacted words, beside the note. The words are bars there too until Show
  /// words, a word is added as dots, and removing one asks while the words are covered.
  /// </summary>
  public class RedactedWordsWindowTests {
    private const string Text = "Project Falcon - call notes\r\nContact: Anna Keller, 555 0142\r\nFalcon starts in March";

    internal static void InList(string words, Action<TextEditWindow, RedactedWordsWindow> check, string name = "Call notes") {
      RedactionBarTests.InNote(Text, words, (window, editor) => {
        window.OpenRedactedWords();
        WpfAppHost.Pump();
        check(window, window.WordsWindow);
      }, window => window.Shortcut.Name = name);
    }

    private static T Part<T>(RedactedWordsWindow list, string name) where T : class => Assert.IsAssignableFrom<T>(list.FindName(name));

    private static FrameworkElement[] Rows(RedactedWordsWindow list) =>
      WpfAppHost.VisualDescendants<FrameworkElement>(list).Where(e => (e.Tag as string) == "Row").ToArray();

    private static Button RemoveButton(FrameworkElement row) => WpfAppHost.VisualDescendants<Button>(row).Single();

    private static string[] ShownTexts(DependencyObject root) =>
      WpfAppHost.VisualDescendants<TextBlock>(root).Where(t => t.IsVisible).Select(t => t.Text).Where(t => t.Length > 0).ToArray();

    private static void Click(ButtonBase button) {
      button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
      WpfAppHost.Pump();
    }

    private static string[] Words(TextEditWindow window) => NoteRedactions.Parse(DataStore.Shortcuts.Get(window.Shortcut.ID).NoteRedactions).ToArray();

    [Fact]
    public void The_list_has_a_covered_row_per_word_with_its_places() {
      InList("Falcon\nAnna Keller\nnot there", (window, list) => {
        Assert.Equal("Call notes - Redacted words", list.Title);
        Assert.Same(window, list.Owner);
        FrameworkElement[] rows = Rows(list);
        Assert.Equal(3, rows.Length);
        Assert.Equal(new[] { "2", "1", "0" }, rows.Select(r => ShownTexts(r)[1]).ToArray());
        Assert.All(rows, r => Assert.Contains(WpfAppHost.VisualDescendants<Rectangle>(r), b => b.IsVisible && b.Width == 72 && b.Height == 12));
        Assert.DoesNotContain(ShownTexts(list), t => t.Contains("Falcon") || t.Contains("Keller"));
        // Nor for a screen reader.
        Assert.DoesNotContain(WpfAppHost.VisualDescendants<UIElement>(list), e => (AutomationProperties.GetName(e) + AutomationProperties.GetHelpText(e)).Contains("Falcon"));
        Assert.Equal("This only covers words on the screen. The text is saved as it is, and Copy gives the real words.", Part<TextBlock>(list, "TextInfo").Text);
      });
    }

    [Fact]
    public void All_has_the_colour_of_the_other_controls() {
      InList("Falcon", (window, list) => {
        Button all = Part<Button>(list, "ButtonAll");
        Assert.Equal(list.Foreground.ToString(), all.Foreground.ToString());
        Assert.Equal(list.Foreground.ToString(), Part<TextBlock>(list, "CrossAll").Foreground.ToString());
      });
    }

    [Fact]
    public void The_list_is_modal_and_belongs_to_its_note() {
      RedactionBarTests.InNote(Text, "Falcon", (window, editor) => {
        List<Window> modal = new List<Window>();
        MDSHO.Helpers.ModalClickFeedback.ShowDialogCore = w => {
          modal.Add(w);
          Assert.Same(w, window.WordsWindow);
          Assert.Same(window, w.Owner);
          w.Close();
          return false;
        };
        window.OpenRedactedWords();
        Assert.IsType<RedactedWordsWindow>(Assert.Single(modal));
        Assert.Null(window.WordsWindow);
      });
    }

    [Fact]
    public void One_list_per_note_that_closes_with_it_and_follows_its_name() {
      RedactedWordsWindow opened = null;
      InList("Falcon", (window, list) => {
        opened = list;
        window.OpenRedactedWords();
        Assert.Same(list, window.WordsWindow);
        window.Shortcut.Name = "Bakery";
        Assert.Equal("Bakery - Redacted words", list.Title);
        list.Close();
        Assert.Null(window.WordsWindow);
        window.OpenRedactedWords();
        opened = window.WordsWindow;
        Assert.NotSame(list, opened);
      });
      Assert.False(opened.IsVisible);
    }

    [Fact]
    public void Only_the_name_of_the_note_is_shortened_in_the_title() {
      InList("Falcon", (window, list) => {
        MDSHO.Controls.DialogTitleBar bar = Part<MDSHO.Controls.DialogTitleBar>(list, "TitleBar");
        TextBlock name = (TextBlock)bar.FindName("TextTitle"), rest = (TextBlock)bar.FindName("TextRest");
        Assert.Equal(TextTrimming.CharacterEllipsis, name.TextTrimming);
        Assert.Equal(" - Redacted words", rest.Text);
        Point end = rest.TranslatePoint(new Point(rest.ActualWidth, 0), list);
        Assert.InRange(end.X, 200, list.ActualWidth - 40);
      }, "Call notes for the spring campaign with Maple Street Bakery and all of its friends");
    }

    [Fact]
    public void The_bar_in_the_title_is_level_with_the_text_and_Add_is_a_quiet_button() {
      InList("Falcon", (window, list) => {
        MDSHO.Controls.DialogTitleBar bar = Part<MDSHO.Controls.DialogTitleBar>(list, "TitleBar");
        System.Windows.Shapes.Path icon = (System.Windows.Shapes.Path)bar.FindName("PathGlyph");
        Assert.True(icon.IsVisible);
        Rect shape = icon.Data.Bounds;
        Assert.Equal(new Size(14, 10), shape.Size);
        double middle = icon.TranslatePoint(new Point(0, shape.Y + shape.Height / 2), bar).Y;
        Assert.InRange(middle, bar.ActualHeight / 2, bar.ActualHeight / 2 + 1);
        Assert.Same(list.FindResource("StyleQuietButton"), Part<Button>(list, "ButtonAdd").Style);
      });
    }

    [Fact]
    public void The_dot_beside_Word_shows_and_hides_the_words_here_and_in_the_note() {
      InList("Falcon\nAnna Keller", (window, list) => {
        Button toggle = Part<Button>(list, "ButtonShow");
        Assert.Equal(("●", "Show words", "Show words"), ((string)toggle.Content, (string)toggle.ToolTip, AutomationProperties.GetName(toggle)));
        Assert.Equal("Add a word (shows as dots)", Part<TextBlock>(list, "TextAdd").Text);
        Click(toggle);
        Assert.True(window.IsShowingRedacted);
        Assert.Equal(("○", "Hide words", "Hide words"), ((string)toggle.Content, (string)toggle.ToolTip, AutomationProperties.GetName(toggle)));
        Assert.Equal(new[] { "Falcon", "Anna Keller" }, Rows(list).Select(r => ShownTexts(r)[1]).ToArray());
        Assert.Equal("Add a word", Part<TextBlock>(list, "TextAdd").Text);
        window.ToggleShowRedacted();
        WpfAppHost.Pump();
        Assert.Equal("●", toggle.Content);
        Assert.DoesNotContain("Falcon", ShownTexts(list));
      });
    }

    [Fact]
    public void Space_shows_the_words_and_Enter_never_does() {
      InList("Falcon", (window, list) => {
        Button toggle = Part<Button>(list, "ButtonShow");
        Assert.True(toggle.Focusable && toggle.IsTabStop);
        RawKeys.Press(toggle, Key.Enter);
        Assert.False(window.IsShowingRedacted);
        KeyEventArgs enter = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(toggle), 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        toggle.RaiseEvent(enter);
        Assert.True(enter.Handled);
      });
    }

    [Fact]
    public void A_word_is_added_as_dots_and_the_typed_text_moves_along_when_words_show() {
      InList("Falcon", (window, list) => {
        PasswordBox dots = Part<PasswordBox>(list, "BoxDots");
        TextBox plain = Part<TextBox>(list, "BoxPlain");
        Button add = Part<Button>(list, "ButtonAdd");
        Assert.True(dots.IsVisible);
        Assert.False(plain.IsVisible);
        Assert.False(add.IsEnabled);
        dots.Password = "4";
        Assert.False(add.IsEnabled);
        dots.Password = "Anna Keller";
        Assert.True(add.IsEnabled && add.IsDefault);
        Click(add);
        Assert.Equal(new[] { "Falcon", "Anna Keller" }, Words(window));
        Assert.Equal("", dots.Password);
        Assert.Equal(2, Rows(list).Length);
        Assert.Equal(3, RedactionBarTests.Bars(window.Editor).Length);
        dots.Password = "555";
        Click(Part<Button>(list, "ButtonShow"));
        Assert.True(plain.IsVisible);
        Assert.False(dots.IsVisible);
        Assert.Equal("555", plain.Text);
        Assert.Equal("", dots.Password);
        plain.Text = "555 0142";
        window.ToggleShowRedacted();
        WpfAppHost.Pump();
        Assert.Equal("555 0142", dots.Password);
        Assert.Equal("", plain.Text);
      });
    }

    [Fact]
    public void Removing_a_covered_word_asks_and_a_shown_one_does_not() {
      InList("Falcon\nAnna Keller\n555 0142", (window, list) => {
        List<string> asked = RedactionMenuTests.Asked(false, () => Click(RemoveButton(Rows(list)[0])));
        Assert.Equal("Remove redaction|Remove this redaction?" + Environment.NewLine + "The word will show in 2 places in the note.", Assert.Single(asked));
        Assert.Equal(3, Words(window).Length);
        RedactionMenuTests.Asked(true, () => Click(RemoveButton(Rows(list)[0])));
        Assert.Equal(new[] { "Anna Keller", "555 0142" }, Words(window));
        window.ToggleShowRedacted();
        WpfAppHost.Pump();
        Assert.Empty(RedactionMenuTests.Asked(true, () => Click(RemoveButton(Rows(list)[0]))));
        Assert.Equal(new[] { "555 0142" }, Words(window));
      });
    }

    [Fact]
    public void Every_cross_is_in_the_middle_of_one_narrow_column_also_when_the_list_scrolls() {
      InList(string.Join("\n", Enumerable.Range(1, 30).Select(i => "word " + i)), (window, list) => {
        Button all = Part<Button>(list, "ButtonAll");
        Assert.DoesNotContain("All", ShownTexts(all));
        TextBlock cross = WpfAppHost.VisualDescendants<TextBlock>(RemoveButton(Rows(list)[0])).Single();
        double Middle(FrameworkElement e) => e.TranslatePoint(new Point(e.ActualWidth / 2, 0), list).X;
        Assert.InRange(RemoveButton(Rows(list)[0]).ActualWidth, 30, 40);
        Assert.Equal(Middle(RemoveButton(Rows(list)[0])), Middle(cross), 0);
        Assert.InRange(Math.Abs(Middle(Part<TextBlock>(list, "CrossAll")) - Middle(cross)), 0, 1);
      });
    }

    [Fact]
    public void All_X_always_asks_and_the_empty_list_has_nothing_to_show() {
      InList("Falcon\nAnna Keller", (window, list) => {
        Button all = Part<Button>(list, "ButtonAll");
        Assert.Equal("Remove all", all.ToolTip);
        window.ToggleShowRedacted();
        List<string> asked = RedactionMenuTests.Asked(false, () => Click(all));
        Assert.Equal("Remove all redactions|Remove all 2 redactions?" + Environment.NewLine + "All these words will show in the note.", Assert.Single(asked));
        Assert.Equal(2, Words(window).Length);
        RedactionMenuTests.Asked(true, () => Click(all));
        Assert.Empty(Words(window));
        Assert.Empty(Rows(list));
        Assert.False(all.IsEnabled);
        Assert.False(Part<Button>(list, "ButtonShow").IsEnabled);
        Assert.False(window.IsShowingRedacted);
      });
    }

    [Fact]
    public void The_places_follow_the_text() {
      InList("Falcon", (window, list) => {
        window.Editor.Text = "Falcon Falcon Falcon";
        list.CountPlaces();
        WpfAppHost.Pump();
        Assert.Equal("3", ShownTexts(Rows(list)[0])[1]);
      });
    }

    [Fact]
    public void Escape_closes_the_list_only() {
      InList("Falcon", (window, list) => {
        KeyEventArgs escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        list.RaiseEvent(escape);
        WpfAppHost.Pump();
        Assert.False(list.IsVisible);
        Assert.True(window.IsVisible);
      });
    }
  }
}
