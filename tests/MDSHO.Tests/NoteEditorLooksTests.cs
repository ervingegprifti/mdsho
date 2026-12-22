using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MDSHO.Editors;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A note's editor puts every letter where a text box puts it, so a note looks as it did, and keeps what a text box
  /// gives for free: tab stops, the selection's look, the clipboard as plain text and a name for screen readers.
  /// </summary>
  public class NoteEditorLooksTests {

    private static readonly string Sample = string.Join("\r\n",
      "Restart the server now, then check the dashboard and call Sam about the trip to the mountains next week.",
      "\tindented\twith\ttabs\t.",
      "    four spaces  and  double  spaces ",
      "",
      "averyveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryverylongwordwithoutanyspace",
      "end-of-text (with brackets), 12.5% and e-mail@example.com or http://example.com/a/very/long/path?query=1");

    private static void InNote(Action<TextEditWindow, INoteEditor> check) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, "note");
        LiveHighlightTests.Shown(window, () => check(window, window.Editor));
      });
    }

    // A text box in a window of its own, set up as the note's was, as big as the note's editor.
    // The room kept free right of a note's text for its hidden vertical scroll bar.
    private static double Gutter(INoteEditor note) {
      System.Windows.Controls.Primitives.ScrollBar bar = NoteImageEditorTests.All<System.Windows.Controls.Primitives.ScrollBar>(note.Element).First(b => b.Orientation == Orientation.Vertical);
      return bar.IsVisible ? 0 : bar.Width + bar.Margin.Left + bar.Margin.Right;
    }

    private static void BesideTextBox(INoteEditor note, string font, double size, bool wrap, string text, Action<INoteEditor> check) {
      TextBox box = new TextBox {
        AcceptsReturn = true, AcceptsTab = true, BorderThickness = new Thickness(0), Padding = new Thickness(20),
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Width = note.Element.ActualWidth, Height = note.Element.ActualHeight
      };
      Window window = new Window { SizeToContent = SizeToContent.WidthAndHeight, Content = box, WindowStyle = WindowStyle.None, UseLayoutRounding = true };
      LiveHighlightTests.Shown(window, () => {
        TextBoxEditor plain = new TextBoxEditor(box);
        foreach (INoteEditor editor in new INoteEditor[] { plain, note }) {
          editor.FontFamily = new FontFamily(font);
          editor.FontSize = size;
          editor.WrapText = wrap;
          editor.Text = text;
          editor.Select(0, 0);
          editor.ScrollToHome();
        }
        WpfAppHost.Pump();
        // The note keeps its vertical bar's room free while the bar is hidden; so does the text box here.
        if (Gutter(note) > 0) {
          box.Padding = new Thickness(20, 20, 20 + Gutter(note), 20);
          WpfAppHost.Pump();
        }
        check(plain);
      });
    }

    // In the text itself, not only in the padding (see EditorPaddingTests).
    [Fact]
    [Trait("Category", "Desktop")] // Its Shift-click sees Shift only on the real desktop (see TestDesktop).
    public void A_click_in_the_text_puts_the_caret_there_and_a_drag_selects() {
      InNote((window, editor) => {
        editor.Text = "Restart the server now. Then check the dashboard.";
        editor.Select(0, 0);
        WpfAppHost.Pump();
        Func<int, Point> at = i => {
          Rect r = editor.GetRectFromCharacterIndex(i);
          return new Point(r.X + 2, r.Y + r.Height / 2);
        };
        RawMouse.Clicks(editor.Element, at(14), 1, 50);
        Assert.Equal(14, editor.CaretIndex);
        Assert.Equal(0, editor.SelectionLength);
        Assert.True(editor.IsKeyboardFocused);
        RawMouse.WithShift(() => RawMouse.Clicks(editor.Element, at(30), 1, 50));
        Assert.Equal(14, editor.SelectionStart);
        Assert.Equal(16, editor.SelectionLength);
        editor.Select(0, 0);
        RawMouse.Drag(editor.Element, at(2), at(33));
        Assert.Equal(2, editor.SelectionStart);
        Assert.Equal(31, editor.SelectionLength);
        editor.Select(0, 0);
        RawMouse.Drag(editor.Element, at(33), at(2));
        Assert.Equal(2, editor.SelectionStart);
        Assert.Equal(31, editor.SelectionLength);
      });
    }

    // Text boxes show no caret beside a selection.
    [Fact]
    public void The_caret_hides_while_text_is_selected() {
      InNote((window, editor) => {
        editor.Text = "Restart the server";
        editor.Focus();
        editor.Select(3, 0);
        WpfAppHost.Pump();
        Assert.True(CaretShows(editor));
        editor.Select(3, 5);
        WpfAppHost.Pump();
        Assert.False(CaretShows(editor));
        editor.Select(3, 0);
        WpfAppHost.Pump();
        Assert.True(CaretShows(editor));
      });
    }

    private static bool CaretShows(INoteEditor editor) {
      ICSharpCode.AvalonEdit.Editing.Caret caret = ((ICSharpCode.AvalonEdit.Editing.TextArea)editor.InputElement).Caret;
      return (bool)typeof(ICSharpCode.AvalonEdit.Editing.Caret)
        .GetField("visible", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(caret);
    }

    // A text box marks a selected line end with a block half the text size wide, also on an empty line.
    [Fact]
    public void A_selected_line_end_is_marked_after_the_text_of_its_line() {
      InNote((window, editor) => {
        editor.FontSize = 20;
        editor.Text = "ab\r\n\r\ncd";
        editor.Focus();
        editor.SelectAll();
        WpfAppHost.Pump();
        FrameworkElement element = editor.Element;
        RenderTargetBitmap picture = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(element);
        // Past the end of the first line and of the empty one.
        foreach (int end in new[] { 2, 4 }) {
          Rect at = editor.GetRectFromCharacterIndex(end);
          int y = (int)(at.Y + at.Height / 2);
          uint empty = Pixel(picture, (int)at.X + 40, y);
          Assert.NotEqual(empty, Pixel(picture, (int)at.X + 3, y));
          Assert.NotEqual(empty, Pixel(picture, (int)at.X + 8, y));
          Assert.Equal(empty, Pixel(picture, (int)at.X + 13, y));
        }
        // The text's last line has no end to select.
        Rect last = editor.GetRectFromCharacterIndex(editor.Text.Length);
        int row = (int)(last.Y + last.Height / 2);
        Assert.Equal(Pixel(picture, (int)last.X + 40, row), Pixel(picture, (int)last.X + 5, row));
      });
    }

    [Fact]
    public void A_selection_ending_at_the_start_of_a_line_leaves_that_line_alone_and_is_one_even_shade() {
      InNote((window, editor) => {
        editor.FontSize = 20;
        editor.Text = "    |    ".Replace("|", Environment.NewLine);
        editor.Focus();
        editor.Select(0, 6);
        WpfAppHost.Pump();
        FrameworkElement element = editor.Element;
        RenderTargetBitmap picture = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(element);
        Rect end = editor.GetRectFromCharacterIndex(4), next = editor.GetRectFromCharacterIndex(6);
        int y = (int)(end.Y + end.Height / 2);
        uint shade = Pixel(picture, (int)end.X - 8, y);
        for (int x = (int)end.X - 4; x <= (int)end.X + 8; x++) {
          Assert.Equal(shade, Pixel(picture, x, y));
        }
        int below = (int)(next.Y + next.Height / 2);
        for (int x = (int)next.X - 1; x <= (int)next.X + 2; x++) {
          Assert.Equal(Pixel(picture, (int)next.X + 60, below), Pixel(picture, x, below));
        }
      });
    }

    private static uint Pixel(BitmapSource picture, int x, int y) {
      uint[] pixel = new uint[1];
      picture.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
      return pixel[0];
    }

    [Theory]
    [InlineData("Courier New", 16, false)]
    [InlineData("Courier New", 16, true)]
    [InlineData("Consolas", 16, true)]
    [InlineData("Segoe UI", 16, true)]
    [InlineData("Arial", 24, true)]
    [InlineData("Segoe UI", 12, false)]
    public void Every_letter_is_where_a_text_box_puts_it(string font, double size, bool wrap) {
      InNote((window, editor) => BesideTextBox(editor, font, size, wrap, Sample, plain => {
        Assert.Equal(plain.LineCount, editor.LineCount);
        List<string> differences = new List<string>();
        for (int line = 0; line < plain.LineCount; line++) {
          if (plain.GetCharacterIndexFromLineIndex(line) != editor.GetCharacterIndexFromLineIndex(line) || plain.GetLineLength(line) != editor.GetLineLength(line)) {
            differences.Add("row " + line + ": " + plain.GetCharacterIndexFromLineIndex(line) + "+" + plain.GetLineLength(line)
              + " / " + editor.GetCharacterIndexFromLineIndex(line) + "+" + editor.GetLineLength(line));
          }
        }
        Assert.True(differences.Count == 0, string.Join("; ", differences));
        for (int i = 0; i <= Sample.Length; i++) {
          if (i > 0 && Sample[i - 1] == '\r') {
            continue;
          }
          Rect there = plain.GetRectFromCharacterIndex(i), here = editor.GetRectFromCharacterIndex(i);
          if (Math.Abs(there.X - here.X) > 1 || Math.Abs(there.Y - here.Y) > 1 || Math.Abs(there.Height - here.Height) > 0.5) {
            differences.Add(i + ": " + there + " / " + here);
          }
        }
        Assert.True(differences.Count == 0, differences.Count + " places differ: " + string.Join("; ", differences.Take(12)));
        Assert.Equal(plain.GetFirstVisibleLineIndex(), editor.GetFirstVisibleLineIndex());
        Assert.Equal(plain.GetLastVisibleLineIndex(), editor.GetLastVisibleLineIndex());
        Assert.Equal(plain.TextAreaIn(plain.Element), editor.TextAreaIn(editor.Element));
      }));
    }

    [Theory]
    [InlineData("Courier New", 16)]
    [InlineData("Segoe UI", 16)]
    [InlineData("Consolas", 24)]
    public void A_tab_stop_is_every_four_times_the_text_size(string font, double size) {
      InNote((window, editor) => {
        editor.FontFamily = new FontFamily(font);
        editor.FontSize = size;
        editor.Text = "\ta\t\tb";
        WpfAppHost.Pump();
        double start = editor.GetRectFromCharacterIndex(0).X;
        Assert.Equal(start + 4 * size, editor.GetRectFromCharacterIndex(1).X, 1);
        Assert.Equal(start + 12 * size, editor.GetRectFromCharacterIndex(4).X, 1);
        // And still after the size changes.
        editor.FontSize = size * 2;
        WpfAppHost.Pump();
        Assert.Equal(editor.GetRectFromCharacterIndex(0).X + 8 * size, editor.GetRectFromCharacterIndex(1).X, 1);
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void Shift_tab_types_a_tab_too(string kind) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, kind);
        LiveHighlightTests.Shown(window, () => {
          INoteEditor editor = window.Editor;
          editor.Text = "ab";
          editor.Select(1, 0);
          RawKeys.Press(editor.InputElement, Key.Tab, ModifierKeys.Shift);
          Assert.Equal("a\tb", editor.Text);
        });
      });
    }

    [Theory]
    [MemberData(nameof(EditorKinds.Every), MemberType = typeof(EditorKinds))]
    public void The_home_key_goes_before_the_indent(string kind) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, kind);
        LiveHighlightTests.Shown(window, () => {
          INoteEditor editor = window.Editor;
          editor.Text = "    milk";
          editor.Select(6, 0);
          RawKeys.Press(editor.InputElement, Key.Home);
          Assert.Equal(0, editor.CaretIndex);
          RawKeys.Press(editor.InputElement, Key.Home);
          Assert.Equal(0, editor.CaretIndex);
          editor.Select(6, 0);
          RawKeys.Press(editor.InputElement, Key.Home, ModifierKeys.Shift);
          Assert.Equal("    mi", editor.SelectedText);
        });
      });
    }

    // ---- The clipboard ----

    [Fact]
    public void Copy_and_cut_put_just_the_selected_text_on_the_clipboard_with_its_line_ends() {
      InNote((window, editor) => {
        AvalonNoteEditor note = Assert.IsType<AvalonNoteEditor>(editor);
        List<IDataObject> written = new List<IDataObject>();
        note.ClipboardTarget = written.Add;
        editor.Text = "one\ntwo\r\nthree";
        editor.Select(1, 8);
        ApplicationCommands.Copy.Execute(null, editor.InputElement);
        IDataObject data = Assert.Single(written);
        Assert.Equal("ne\ntwo\r\n", data.GetData(DataFormats.UnicodeText));
        Assert.DoesNotContain(DataFormats.Html, data.GetFormats(false));
        Assert.DoesNotContain(DataFormats.Rtf, data.GetFormats(false));
        ApplicationCommands.Cut.Execute(null, editor.InputElement);
        WpfAppHost.Pump();
        Assert.Equal("othree", editor.Text);
        editor.Undo();
        WpfAppHost.Pump();
        Assert.Equal("one\ntwo\r\nthree", editor.Text);
        // Nothing selected: nothing is copied, no whole line either.
        written.Clear();
        editor.Select(2, 0);
        Assert.False(ApplicationCommands.Copy.CanExecute(null, editor.InputElement));
        Assert.False(ApplicationCommands.Cut.CanExecute(null, editor.InputElement));
        Assert.Empty(written);
      });
    }

    [Fact]
    public void Pasting_rich_content_puts_only_its_plain_text_and_a_picture_alone_puts_nothing() {
      InNote((window, editor) => {
        AvalonNoteEditor note = Assert.IsType<AvalonNoteEditor>(editor);
        editor.Text = "ab";
        editor.Select(1, 0);
        DataObject rich = new DataObject();
        rich.SetData(DataFormats.Html, "<b>bold</b>");
        rich.SetData(DataFormats.Rtf, @"{\rtf1 bold}");
        rich.SetData(DataFormats.UnicodeText, "bold");
        note.ClipboardSource = () => rich;
        ApplicationCommands.Paste.Execute(null, editor.InputElement);
        WpfAppHost.Pump();
        Assert.Equal("aboldb", editor.Text);
        Assert.Equal((5, 0), (editor.SelectionStart, editor.SelectionLength));
        DataObject picture = new DataObject();
        picture.SetData(DataFormats.Bitmap, new System.Drawing.Bitmap(2, 2));
        note.ClipboardSource = () => picture;
        ApplicationCommands.Paste.Execute(null, editor.InputElement);
        WpfAppHost.Pump();
        Assert.Equal("aboldb", editor.Text);
      });
    }

    // ---- Screen readers ----

    [Fact]
    public void The_part_with_the_keyboard_is_a_named_field_for_screen_readers() {
      InNote((window, editor) => {
        editor.Text = "milk";
        WpfAppHost.Pump();
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(editor.InputElement);
        Assert.Equal("Note", peer.GetName());
        Assert.Equal("TextComment", peer.GetAutomationId());
        Assert.Contains(peer.GetAutomationControlType(), new[] { AutomationControlType.Edit, AutomationControlType.Document });
        Assert.True(peer.IsKeyboardFocusable());
        IValueProvider value = peer.GetPattern(PatternInterface.Value) as IValueProvider;
        Assert.NotNull(value);
        Assert.False(value.IsReadOnly);
        Assert.Equal("milk", value.Value);
      });
    }

    // ---- The look ----

    [Theory]
    [MemberData(nameof(EditorKinds.Note), MemberType = typeof(EditorKinds))]
    public void The_caret_has_the_text_colour_of_the_note(string kind) {
      InNote((window, editor) => {
        Assert.Equal(((SolidColorBrush)editor.Foreground).Color, ((SolidColorBrush)editor.CaretBrush).Color);
        window.Shortcut.NoteColors.TextColor = "#FF123456";
        WpfAppHost.Pump();
        Assert.Equal(Color.FromRgb(0x12, 0x34, 0x56), ((SolidColorBrush)editor.CaretBrush).Color);
      });
    }

    [Fact]
    public void The_selection_looks_like_a_text_boxes_and_shows_only_with_the_keyboard() {
      InNote((window, editor) => {
        ICSharpCode.AvalonEdit.Editing.TextArea area = Assert.IsAssignableFrom<ICSharpCode.AvalonEdit.Editing.TextArea>(editor.InputElement);
        window.Shortcut.NoteColors.TextColor = "#FF000000";
        editor.Text = "milk and eggs";
        editor.Focus();
        editor.Select(0, 4);
        WpfAppHost.Pump();
        Assert.True(editor.IsKeyboardFocused);
        SolidColorBrush shade = (SolidColorBrush)area.SelectionBrush;
        Assert.Equal((SystemColors.HighlightColor, 0.4), (shade.Color, shade.Opacity));
        // The black text under the see-through highlight.
        Color over = SystemColors.HighlightColor;
        Assert.Equal(Color.FromRgb((byte)Math.Round(over.R * 0.4), (byte)Math.Round(over.G * 0.4), (byte)Math.Round(over.B * 0.4)),
          ((SolidColorBrush)area.SelectionForeground).Color);
        // A menu keeps it, another field doesn't.
        ContextMenu menu = window.BuildTextMenu();
        editor.Element.ContextMenu = menu;
        menu.PlacementTarget = editor.Element;
        menu.IsOpen = true;
        WpfAppHost.Pump();
        Assert.Equal(0.4, ((SolidColorBrush)area.SelectionBrush).Opacity);
        Assert.Equal(SystemColors.HighlightColor, ((SolidColorBrush)area.SelectionBrush).Color);
        menu.IsOpen = false;
        WpfAppHost.Pump();
        TextBox other = new TextBox();
        LiveHighlightTests.Named<Grid>(window, "RootGrid").Children.Add(other);
        WpfAppHost.Pump();
        other.Focus();
        WpfAppHost.Pump();
        Assert.Equal(Colors.Transparent, ((SolidColorBrush)area.SelectionBrush).Color);
        Assert.Null(area.SelectionForeground);
        Assert.Equal("milk", editor.SelectedText);
      });
    }
  }
}
