using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Shapes;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;
using MDSHO.Editors;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The Text history menu shows an earlier text in the window while its date is highlighted. The text of the window
  /// itself must never change by that: only a click does something.
  /// </summary>
  [Trait("Category", "Desktop")] // Its menus take the keyboard only on the real desktop (see TestDesktop).
  public class HistoryPreviewTests {

    private const string Current = "milk\r\neggs\r\nbread", Older = "milk\r\nbutter", Oldest = "tea";

    // ---- Helpers ----

    // A window with a saved text and two earlier ones.
    private static void InWindow(string kind, string current, string[] earlier, Action<TextEditWindow> check, Action<ShortcutViewModel> before = null) {
      LiveHighlightTests.WithGroup(f => {
        ShortcutViewModel button = LiveHighlightTests.Open(f, kind).Shortcut;
        switch (kind) {
          case "note": button.SaveNoteText(current); break;
          case "snippet": button.SaveSnippetText(current); break;
          default: button.SaveComment(current); break;
        }
        for (int i = 0; i < earlier.Length; i++) {
          DataStore.History.Add(new HistoryEntry {
            ShortcutID = button.ID, Field = Field(kind), Text = earlier[i], KeptAt = TextHistory.Stamp(new DateTime(2026, 1, 28, 9, 0, 0).AddDays(-i))
          });
        }
        before?.Invoke(button);
        TextEditWindow window = kind == "note" ? TextEditWindow.ForNote(button) : kind == "snippet" ? TextEditWindow.ForSnippet(button) : TextEditWindow.ForComment(button);
        LiveHighlightTests.Shown(window, () => check(window));
      });
    }

    private static string Field(string kind) => kind == "comment" ? HistoryFields.Comment : HistoryFields.Text;

    private static string Stored(TextEditWindow window) {
      Shortcut row = DataStore.Shortcuts.Get(window.Shortcut.ID);
      return window.IsNote ? row.NoteText : window.IsSnippetWindow ? row.SnippetText : row.Comment;
    }

    private static string[] Kept(TextEditWindow window) => DataStore.History.GetAll().Select(h => h.ID + h.Field + h.KeptAt + h.Text).ToArray();

    private static MenuItem OpenHistory(TextEditWindow window) => TextMenuPreviewTests.OpenSubmenu(window, "History");

    private static MenuItem Date(MenuItem history, string text) => history.Items.OfType<MenuItem>().Single(i => i.Tag is HistoryEntry h && h.Text == text);

    private static MenuItem NowItem(MenuItem history) => history.Items.OfType<MenuItem>().Single(i => i.Tag as string == "Now");

    private static void Close(TextEditWindow window) => TextMenuPreviewTests.CloseMenu(window.TitleMenu);

    private static string Shown(TextEditWindow window) => window.HistoryPreview?.Text;

    // Everything of the window's own text that a preview must leave alone.
    private static object State(TextEditWindow window) {
      INoteEditor e = window.Editor;
      return (e.Text, e.CaretIndex, e.SelectionStart, e.SelectionLength, Math.Round(e.VerticalOffset, 2), Math.Round(e.HorizontalOffset, 2),
        (e.CanUndo, e.CanRedo, window.HasUnsavedTyping, window.Saved, e.Element.Opacity, Stored(window)), string.Join("|", Kept(window)));
    }

    private static string Lines(int count, Func<int, string> line) => string.Join("\r\n", Enumerable.Range(1, count).Select(line));

    // True when the line of a character is wholly in the part of the editor that shows text.
    private static bool IsInView(INoteEditor editor, int index) {
      Rect at = editor.GetRectFromCharacterIndex(index), area = editor.TextAreaIn(editor.Element);
      return !at.IsEmpty && at.Top >= area.Top - 0.5 && at.Bottom <= area.Bottom + 0.5 && at.X >= area.Left - 0.5 && at.X <= area.Right + 0.5;
    }

    // ---- Showing and putting back ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void A_highlighted_date_shows_its_text_and_leaving_shows_the_current_text(string kind) {
      InWindow(kind, Current, new[] { Older, Oldest }, window => {
        window.Editor.Select(6, 4);
        WpfAppHost.Pump();
        int parts = LiveHighlightTests.Named<Grid>(window, "Body").Children.Count;
        object before = State(window);
        MenuItem history = OpenHistory(window);
        Assert.Null(window.HistoryPreview);
        TextMenuPreviewTests.KeyTo(Date(history, Older));
        Assert.Equal(Older, Shown(window));
        Assert.True(window.HistoryPreview.Element.IsVisible);
        // The window's own text only goes out of sight.
        Assert.Equal(0, window.Editor.Element.Opacity);
        Assert.Equal(Current, window.Editor.Text);
        TextMenuPreviewTests.KeyTo(Date(history, Oldest));
        Assert.Equal(Oldest, Shown(window));
        TextMenuPreviewTests.KeyTo(NowItem(history));
        Assert.Null(window.HistoryPreview);
        Assert.Equal(before, State(window));
        TextMenuPreviewTests.KeyTo(Date(history, Older));
        Assert.Equal(Older, Shown(window));
        Close(window);
        Assert.Null(window.HistoryPreview);
        Assert.Equal(before, State(window));
        // Nothing of it stays in the window.
        Assert.Equal(parts, LiveHighlightTests.Named<Grid>(window, "Body").Children.Count);
      });
    }

    [Fact]
    public void A_block_selection_stays_and_still_types_on_every_line() {
      InWindow("note", Current, new[] { Older }, window => {
        AvalonNoteEditor editor = (AvalonNoteEditor)window.Editor;
        editor.WrapText = false;
        WpfAppHost.Pump();
        NoteBlockSelectionTests.AltDrag(editor, 0, 0, 2, 2);
        Assert.Equal((3, "mi\r\neg\r\nbr"), (editor.BlockRows, editor.SelectedText));
        object before = State(window);
        MenuItem history = OpenHistory(window);
        TextMenuPreviewTests.KeyTo(Date(history, Older));
        Assert.Equal(Older, Shown(window));
        Assert.Equal(0, window.HistoryPreview.BlockRows);
        Close(window);
        Assert.Equal(before, State(window));
        Assert.Equal((3, "mi\r\neg\r\nbr"), (editor.BlockRows, editor.SelectedText));
        RawKeys.Type(editor.InputElement, "-");
        Assert.Equal("-lk\r\n-gs\r\n-ead", editor.Text);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_scroll_place_and_the_selection_stay_as_they_were(string kind) {
      string text = Lines(300, i => i + " a line that is long enough to scroll sideways in every window " + new string('x', 200));
      InWindow(kind, text, new[] { Oldest, "0 new\r\n" + text }, window => {
        window.Editor.Select(9000, 12);
        window.Editor.ScrollToVerticalOffset(1000);
        window.Editor.ScrollToHorizontalOffset(40);
        WpfAppHost.Pump();
        object before = State(window);
        MenuItem history = OpenHistory(window);
        foreach (string earlier in new[] { Oldest, "0 new\r\n" + text, Oldest }) {
          TextMenuPreviewTests.KeyTo(Date(history, earlier));
          Assert.Equal(earlier, Shown(window));
        }
        Close(window);
        Assert.Equal(before, State(window));
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Undo_and_redo_go_on_as_before(string kind) {
      InWindow(kind, Current, new[] { Older }, window => {
        INoteEditor editor = window.Editor;
        editor.CaretIndex = 0;
        editor.SelectedText = "one ";
        WpfAppHost.Pump();
        editor.CaretIndex = editor.Text.Length;
        editor.SelectedText = " two";
        WpfAppHost.Pump();
        Assert.True(editor.Undo());
        Assert.True(window.SaveNoteNow());
        WpfAppHost.Pump();
        Assert.True(editor.CanUndo && editor.CanRedo);
        object before = State(window);
        TextMenuPreviewTests.KeyTo(Date(OpenHistory(window), Older));
        Assert.Equal(Older, Shown(window));
        Close(window);
        Assert.Equal(before, State(window));
        Assert.True(editor.Redo());
        Assert.Equal("one " + Current + " two", editor.Text);
        Assert.True(editor.Undo());
        Assert.True(editor.Undo());
        Assert.Equal(Current, editor.Text);
        Assert.False(editor.CanUndo);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Leaving_the_window_ends_the_preview(string kind) {
      InWindow(kind, Current, new[] { Older }, window => {
        TextMenuPreviewTests.KeyTo(Date(OpenHistory(window), Older));
        Assert.Equal(Older, Shown(window));
        typeof(Window).GetMethod("OnDeactivated", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
          .Invoke(window, new object[] { EventArgs.Empty });
        Assert.Null(window.HistoryPreview);
        Assert.Equal(1, window.Editor.Element.Opacity);
        Close(window);
      });
    }

    // ---- Never saved ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Typing_not_saved_yet_is_saved_during_a_preview_and_the_earlier_text_never_is(string kind) {
      InWindow(kind, Current, new[] { Older }, window => {
        window.Editor.CaretIndex = window.Editor.Text.Length;
        window.Editor.SelectedText = " and jam";
        WpfAppHost.Pump();
        string typed = Current + " and jam";
        string[] kept = Kept(window);
        MenuItem history = OpenHistory(window);
        TextMenuPreviewTests.KeyTo(Date(history, Older));
        Assert.Equal(Older, Shown(window));
        // The save timer runs out while the earlier text shows.
        DateTime until = DateTime.UtcNow.AddSeconds(10);
        while (window.HasUnsavedTyping && DateTime.UtcNow < until) {
          System.Threading.Thread.Sleep(20);
          WpfAppHost.Pump();
        }
        Assert.Equal(Older, Shown(window));
        Assert.Equal(typed, Stored(window));
        Close(window);
        Assert.Equal(typed, window.Editor.Text);
        Assert.Equal(typed, Stored(window));
        Assert.Equal(kept, Kept(window));
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Closing_the_window_during_a_preview_saves_the_typing(string kind) {
      InWindow(kind, Current, new[] { Older }, window => {
        window.Editor.CaretIndex = 0;
        window.Editor.SelectedText = "Jam, ";
        TextMenuPreviewTests.KeyTo(Date(OpenHistory(window), Older));
        Assert.Equal(Older, Shown(window));
        window.Close();
        WpfAppHost.Pump();
        Assert.Equal("Jam, " + Current, Stored(window));
        Assert.Null(window.HistoryPreview);
      });
    }

    // Exit MDSHO and signing out of Windows both save this way.
    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Exiting_during_a_preview_saves_the_typing(string kind) {
      InWindow(kind, Current, new[] { Older }, window => {
        window.Editor.CaretIndex = 0;
        window.Editor.SelectedText = "Jam, ";
        string[] kept = Kept(window);
        TextMenuPreviewTests.KeyTo(Date(OpenHistory(window), Older));
        Assert.Equal(Older, Shown(window));
        try {
          Assert.Empty(TextEditWindow.SaveOpenNotesForExit());
          window.Close();
          WpfAppHost.Pump();
        } finally {
          TextEditWindow.IsExiting = false;
        }
        Assert.Equal("Jam, " + Current, Stored(window));
        Assert.Equal(kept, Kept(window));
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void A_text_that_sync_brings_during_a_preview_shows_after_it(string kind) {
      InWindow(kind, Current, new[] { Older }, window => {
        TextMenuPreviewTests.KeyTo(Date(OpenHistory(window), Older));
        Assert.Equal(Older, Shown(window));
        Assert.True(window.TakeSyncedText("from work"));
        WpfAppHost.Pump();
        Assert.Equal(Older, Shown(window));
        Close(window);
        Assert.Null(window.HistoryPreview);
        Assert.Equal("from work", window.Editor.Text);
        Assert.False(window.HasUnsavedTyping);
        // The text before the sync is kept, as always; the earlier one is there once.
        Assert.Equal(new[] { Current, Older }, window.Shortcut.History(Field(kind)).Select(h => h.Text).OrderBy(t => t != Current));
      });
    }

    // ---- Picking ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void A_click_on_a_previewed_date_picks_it(string kind) {
      InWindow(kind, Current, new[] { Older, Oldest }, window => {
        MenuItem history = OpenHistory(window);
        TextMenuPreviewTests.KeyTo(Date(history, Oldest));
        TextMenuPreviewTests.KeyTo(Date(history, Older));
        TextMenuPreviewTests.Click(Date(history, Older));
        Close(window);
        Assert.Null(window.HistoryPreview);
        Assert.Equal(1, window.Editor.Element.Opacity);
        Assert.Equal(Older, window.Editor.Text);
        Assert.Equal(Older, Stored(window));
        Assert.Equal(new[] { Current, Oldest }, window.Shortcut.History(Field(kind)).Select(h => h.Text));
      });
    }

    // ---- How it looks ----

    [Fact]
    public void Redacted_words_stay_covered_also_while_they_show_in_the_note() {
      InWindow("note", "Call Anna today", new[] { "Falcon plan for Anna" }, window => {
        MenuItem history = OpenHistory(window);
        TextMenuPreviewTests.KeyTo(Date(history, "Falcon plan for Anna"));
        Assert.Equal("▬ plan for Anna\n", RedactionBarTests.Drawn(window.HistoryPreview));
        // A word that sync adds meanwhile is covered at once.
        window.Shortcut.AddRedactions("Anna");
        WpfAppHost.Pump();
        Assert.Equal("▬ plan for ▬\n", RedactionBarTests.Drawn(window.HistoryPreview));
        Close(window);
        window.ToggleShowRedacted();
        TextMenuPreviewTests.KeyTo(Date(OpenHistory(window), "Falcon plan for Anna"));
        Assert.Equal("▬ plan for ▬\n", RedactionBarTests.Drawn(window.HistoryPreview));
        Close(window);
        Assert.True(window.IsShowingRedacted);
      }, note => note.AddRedactions("Falcon"));
    }

    [Fact]
    public void Pictures_and_saved_highlights_show() {
      string picture = null;
      InWindow("note", "plain", new[] { "first" }, window => {
        DataStore.History.Add(new HistoryEntry { ShortcutID = window.Shortcut.ID, Field = HistoryFields.Text, Text = "red art " + picture, KeptAt = "2026-02-01T09:00:00" });
        TextMenuPreviewTests.KeyTo(Date(OpenHistory(window), "red art " + picture));
        Assert.Single(NoteImageEditorTests.Images(window.HistoryPreview));
        Rectangle[] shapes = WpfAppHost.VisualDescendants<Rectangle>(window.HistoryPreviewLayer).Where(r => r.Tag as string == "Saved").ToArray();
        Rectangle shape = Assert.Single(shapes);
        Rect word = window.HistoryPreview.GetRectFromCharacterIndex(4);
        Assert.Equal(word.X, Canvas.GetLeft(shape), 1);
        Assert.Equal(word.Y, Canvas.GetTop(shape), 1);
        Close(window);
      }, note => {
        picture = NoteImageEditorTests.Image(30, 20);
        note.SaveNoteHighlights(NoteHighlights.With("", "art", HighlightColors.All.First()));
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_text_looks_like_the_window_text(string kind) {
      InWindow(kind, Current, new[] { Older }, window => {
        window.PickFont("Consolas");
        window.PickSize(18);
        bool wrap = !window.IsWrapText;
        LiveHighlightTests.Named<Button>(window, "ButtonWrap").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        WpfAppHost.Pump();
        TextMenuPreviewTests.KeyTo(Date(OpenHistory(window), Older));
        INoteEditor own = window.Editor, shown = window.HistoryPreview;
        Assert.Equal(own.FontFamily.Source, shown.FontFamily.Source);
        Assert.Equal(own.FontSize, shown.FontSize);
        Assert.Equal(wrap, shown.WrapText);
        Assert.Equal(own.Foreground.ToString(), shown.Foreground.ToString());
        Assert.Equal(own.Background.ToString(), shown.Background.ToString());
        // The same letters are at the same place.
        Assert.Equal(own.GetRectFromCharacterIndex(2), shown.GetRectFromCharacterIndex(2));
        Close(window);
      });
    }

    // ---- The first difference ----

    [Theory]
    [InlineData("note", false)]
    [InlineData("note", true)]
    [InlineData("comment", false)]
    [InlineData("comment", true)]
    [InlineData("snippet", false)]
    public void The_first_difference_is_in_view(string kind, bool wrap) {
      string Line(int i) => i + " words that fill this line until it has to wrap in the smaller windows, more or less";
      string current = Lines(2000, Line);
      string far = Lines(2000, i => i == 1700 ? "changed here" : Line(i));
      string near = Lines(2000, i => i == 40 ? Line(i) + " changed" : Line(i));
      string cut = Lines(1500, Line);
      InWindow(kind, current, new[] { far, near, cut }, window => {
        if (window.IsWrapText != wrap) {
          LiveHighlightTests.Named<Button>(window, "ButtonWrap").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        window.Editor.CaretIndex = 0;
        window.Editor.ScrollToHome();
        WpfAppHost.Pump();
        object before = State(window);
        MenuItem history = OpenHistory(window);
        foreach (string text in new[] { far, near, cut }) {
          TextMenuPreviewTests.KeyTo(Date(history, text));
          Assert.Equal(text.Length, Shown(window).Length);
          int at = TextHistory.FirstDifference(current, text);
          Assert.True(IsInView(window.HistoryPreview, at), "Not in view: " + at + " of " + text.Length + ", at " + window.HistoryPreview.GetRectFromCharacterIndex(at));
          Assert.True(window.HistoryPreview.VerticalOffset > 100);
        }
        Close(window);
        Assert.Equal(before, State(window));
      });
    }

    [Fact]
    public void A_difference_already_in_view_does_not_scroll() {
      string current = Lines(200, i => "line " + i);
      string earlier = Lines(200, i => i == 60 ? "changed" : "line " + i);
      InWindow("note", current, new[] { earlier }, window => {
        window.Editor.ScrollToHome();
        WpfAppHost.Pump();
        window.Editor.ScrollToVerticalOffset(window.Editor.GetRectFromCharacterIndex(current.IndexOf("line 52")).Top);
        WpfAppHost.Pump();
        double top = window.Editor.VerticalOffset;
        Assert.True(top > 100);
        TextMenuPreviewTests.KeyTo(Date(OpenHistory(window), earlier));
        Assert.Equal(top, window.HistoryPreview.VerticalOffset, 1);
        Close(window);
      });
    }

    // ---- Speed ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Moving_fast_over_a_full_list_shows_only_the_last_text(string kind) {
      string text = Lines(5000, i => i + " some words in a long text that goes on and on");
      string[] earlier = Enumerable.Range(0, 50).Select(i => text + " " + i).ToArray();
      InWindow(kind, text, earlier, window => {
        MenuItem history = OpenHistory(window);
        TextMenuPreviewTests.KeyTo(Date(history, earlier[0]));
        List<int> lengths = new List<int>();
        int shows = 0;
        window.HistoryPreview.TextChanged += (s, e) => shows++;
        System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 1; i < 50; i++) {
          Date(history, earlier[i]).Focus();
        }
        long moving = time.ElapsedMilliseconds;
        WpfAppHost.Pump();
        Assert.Equal(earlier[49], Shown(window));
        Assert.Equal(1, shows);
        Assert.True(moving < 1000, "Moving over 49 dates took " + moving + " ms");
        Close(window);
      }, button => TextHistorySetting.SetKeep(50));
    }

    // ---- The menu ----

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_menu_shows_only_dates_and_the_PC_and_reads_them_out(string kind) {
      InWindow(kind, Current, new[] { Older }, window => {
        DataStore.History.Add(new HistoryEntry { ShortcutID = window.Shortcut.ID, Field = Field(kind), Text = Oldest, KeptAt = "2026-01-29T18:30:00", FromPc = "WORK_PC" });
        Func<DateTime> oldNow = TextEditWindow.Now;
        TextEditWindow.Now = () => new DateTime(2026, 1, 30, 10, 0, 0);
        try {
          MenuItem history = OpenHistory(window);
          string[] names = history.Items.OfType<MenuItem>().Select(i => UIElementAutomationPeer.CreatePeerForElement(i).GetName()).ToArray();
          Assert.Equal(new[] { "Now", "Yesterday 18:30:00  ·  from WORK_PC", "28 Jan 09:00:00", "Clear history..." }, names);
          // Drawn as it is read: an underscore in a PC name is not a menu key.
          Assert.Contains("Yesterday 18:30:00  ·  from WORK_PC", WpfAppHost.VisualDescendants<AccessText>(Date(history, Oldest)).Select(t => t.Text.Replace("__", "_"))
            .Concat(WpfAppHost.VisualDescendants<TextBlock>(Date(history, Oldest)).Select(t => t.Text)));
          Assert.Equal("Yesterday 18:30:00  ·  from WORK__PC", Date(history, Oldest).Header);
          Close(window);
        } finally {
          TextEditWindow.Now = oldNow;
        }
      });
    }
  }
}
