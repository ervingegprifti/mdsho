using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Rendering;
using MDSHO.Core;
using MDSHO.Editors;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>Web addresses in a note: found in the text, underlined, opened with Ctrl and a click or from the menu.</summary>
  public class NoteLinksTests {

    // ---- Finding them ----

    [Theory]
    [InlineData("see https://example.com/a?b=1#c now", "https://example.com/a?b=1#c")]
    [InlineData("http://intranet/start", "http://intranet/start")]
    [InlineData("HTTPS://Example.com", "HTTPS://Example.com")]
    [InlineData("go to www.example.com.", "www.example.com")]
    [InlineData("(https://example.com/x)", "https://example.com/x")]
    [InlineData("https://en.wikipedia.org/wiki/Ada_(language), nice", "https://en.wikipedia.org/wiki/Ada_(language)")]
    [InlineData("\"https://example.com/x\"!", "https://example.com/x")]
    [InlineData("<https://example.com/x>", "https://example.com/x")]
    [InlineData("https://a.com, https://b.com; www.c.com", "https://a.com|https://b.com|www.c.com")]
    [InlineData("http://localhost:5000/x", "http://localhost:5000/x")]
    [InlineData("https://example.com/\u00fcber", "https://example.com/\u00fcber")]
    [InlineData("https://example.com\r\nnext", "https://example.com")]
    [InlineData("https://example.com\tnext", "https://example.com")]
    public void Addresses_are_found_without_the_signs_around_them(string text, string links) {
      Assert.Equal(links.Split('|'), NoteLinks.Find(text).Select(l => text.Substring(l.Start, l.Length)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("https://")]
    [InlineData("www.")]
    [InlineData("www.example")]
    [InlineData("www..com")]
    [InlineData("awww.example.com")]
    [InlineData("xhttps://example.com")]
    [InlineData("file:///C:/a.txt")]
    [InlineData("ftp://example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("me@www.example.com")]
    [InlineData("example.com")]
    public void Other_text_is_not_a_link(string text) {
      Assert.Empty(NoteLinks.Find(text));
    }

    [Fact]
    public void A_picture_right_after_a_link_is_not_part_of_it() {
      string text = "https://example.com" + NoteImageText.Marker;
      Assert.Equal((0, 19), Assert.Single(NoteLinks.Find(text)));
    }

    [Theory]
    [InlineData("www.example.com", "https://www.example.com")]
    [InlineData("WWW.example.com/a", "https://WWW.example.com/a")]
    [InlineData("http://example.com/a", "http://example.com/a")]
    public void The_address_to_open_is_a_whole_one(string link, string address) {
      Assert.Equal(address, NoteLinks.AddressOf(link));
    }

    [Fact]
    public void A_very_long_line_is_searched_fast() {
      string text = new string('(', 200000) + " https://example.com/" + new string(')', 200000) + string.Concat(Enumerable.Repeat(" www.", 50000));
      System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
      Assert.Single(NoteLinks.Find(text));
      Assert.True(watch.ElapsedMilliseconds < 2000, watch.ElapsedMilliseconds + " ms");
    }

    // ---- In the note ----

    private const string Text = "Docs: https://example.com/docs\r\nplain line\r\nwww.example.org";
    private const int InDocs = 12, InPlain = 35, InWww = 50;

    private static string[] Underlined(AvalonNoteEditor editor) {
      TextView view = ((ICSharpCode.AvalonEdit.TextEditor)editor.Element).TextArea.TextView;
      view.EnsureVisualLines();
      List<string> found = new List<string>();
      foreach (VisualLine line in view.VisualLines) {
        string run = "";
        foreach (VisualLineElement e in line.Elements) {
          bool link = e.TextRunProperties.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Underline) == true;
          if (link) {
            run += editor.Text.Substring(line.FirstDocumentLine.Offset + e.RelativeTextOffset, e.DocumentLength);
          } else if (run != "") {
            found.Add(run);
            run = "";
          }
        }
        if (run != "") {
          found.Add(run);
        }
      }
      return found.ToArray();
    }

    private static Point At(INoteEditor editor, int index) {
      Rect letter = editor.GetRectFromCharacterIndex(index);
      return new Point(letter.X + 2, letter.Y + letter.Height / 2);
    }

    private static List<string> Opened(Action body, Exception fails = null) {
      List<string> opened = new List<string>();
      Action<string> old = TextEditWindow.OpenLink;
      TextEditWindow.OpenLink = a => {
        opened.Add(a);
        if (fails != null) {
          throw fails;
        }
      };
      try {
        body();
      } finally {
        TextEditWindow.OpenLink = old;
      }
      return opened;
    }

    [Fact]
    public void Links_are_underlined_also_while_typing_and_the_text_stays() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        Assert.Equal(new[] { "https://example.com/docs", "www.example.org" }, Underlined(editor));
        editor.Select(30, 0);
        RawKeys.Type(editor.InputElement, "2");
        WpfAppHost.Pump();
        Assert.Equal("https://example.com/docs2", Underlined(editor)[0]);
        Assert.Equal(Text.Insert(30, "2"), editor.Text);
      });
    }

    [Fact]
    public void Underlines_do_not_move_the_text() {
      string links = string.Join(" ", Enumerable.Repeat("https://example.com/AVAWATo", 12));
      string plain = links.Replace("https://", "https:/_");
      double[] Lefts(string text) {
        double[] at = null;
        RedactionBarTests.InNote(text, "", (window, editor) => at = new[] { 0, 9, 27, 28, 60, 200, 300 }.Select(i => editor.GetRectFromCharacterIndex(i).X).ToArray());
        return at;
      }
      double[] a = Lefts(links), b = Lefts(plain);
      for (int i = 0; i < a.Length; i++) {
        Assert.Equal(b[i], a[i], 1);
      }
    }

    [Fact]
    public void Ctrl_and_a_click_opens_and_leaves_the_caret() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        editor.Select(InPlain, 0);
        List<string> opened = Opened(() => RawMouse.WithCtrl(() => {
          RawMouse.Clicks(editor.Element, At(editor, InDocs), 1, 0);
          RawMouse.Clicks(editor.Element, At(editor, InWww), 1, 0);
        }));
        Assert.Equal(new[] { "https://example.com/docs", "https://www.example.org" }, opened);
        Assert.Equal((InPlain, 0), (editor.SelectionStart, editor.SelectionLength));
      });
    }

    [Fact]
    public void A_plain_click_only_moves_the_caret_and_Ctrl_beside_a_link_opens_nothing() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        Assert.Empty(Opened(() => {
          RawMouse.Clicks(editor.Element, At(editor, InDocs), 1, 0);
          Assert.Equal(InDocs, editor.SelectionStart);
          RawMouse.WithCtrl(() => RawMouse.Clicks(editor.Element, At(editor, InPlain), 1, 0));
        }));
      });
    }

    [Fact]
    public void Letting_go_beside_the_link_opens_nothing() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        Assert.Empty(Opened(() => RawMouse.WithCtrl(() => RawMouse.Drag(editor.Element, At(editor, InDocs), At(editor, InPlain)))));
      });
    }

    [Fact]
    public void A_link_that_can_not_be_opened_says_so_without_an_error() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        int said = 0;
        Action<Window> old = TextEditWindow.LinkNotOpened;
        TextEditWindow.LinkNotOpened = w => said++;
        try {
          Opened(() => RawMouse.WithCtrl(() => RawMouse.Clicks(editor.Element, At(editor, InDocs), 1, 0)), new Win32Exception(1155));
        } finally {
          TextEditWindow.LinkNotOpened = old;
        }
        Assert.Equal(1, said);
      });
    }

    [Fact]
    public void A_link_with_a_redacted_part_is_no_link_until_the_words_show() {
      RedactionBarTests.InNote(Text, "docs", (window, editor) => {
        Assert.Equal(new[] { "www.example.org" }, Underlined(editor));
        Assert.Equal("", editor.LinkAt(InDocs));
        Assert.Empty(Opened(() => RawMouse.WithCtrl(() => RawMouse.Clicks(editor.Element, At(editor, InDocs), 1, 0))));
        editor.ShowRedacted = true;
        WpfAppHost.Pump();
        Assert.Equal("https://example.com/docs", editor.LinkAt(InDocs));
        Assert.Equal(2, Underlined(editor).Length);
        editor.ShowRedacted = false;
        WpfAppHost.Pump();
        Assert.Equal(new[] { "www.example.org" }, Underlined(editor));
      });
    }

    [Fact]
    public void LinkAt_knows_the_edges() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        Assert.Equal("", editor.LinkAt(5));
        Assert.Equal("https://example.com/docs", editor.LinkAt(6));
        Assert.Equal("https://example.com/docs", editor.LinkAt(29));
        Assert.Equal("", editor.LinkAt(30));
        Assert.Equal("", editor.LinkAt(-1));
        Assert.Equal("", editor.LinkAt(Text.Length));
      });
    }

    // ---- The menu ----

    private static MenuItem Item(ContextMenu menu, string tag) => menu.Items.OfType<MenuItem>().SingleOrDefault(i => (string)i.Tag == tag);

    [Fact]
    public void The_menu_on_a_link_starts_with_Open_and_Copy_link() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        window.TextMenuAt = InWww;
        ContextMenu menu = window.BuildTextMenu();
        Assert.Equal(new[] { "OpenLink", "CopyLink", null }, menu.Items.Cast<object>().Take(3).Select(i => (i as MenuItem)?.Tag as string));
        Assert.Equal(("Open link", "Copy link"), (Item(menu, "OpenLink").Header, Item(menu, "CopyLink").Header));
        Assert.Equal(new[] { "https://www.example.org" }, Opened(() => Item(menu, "OpenLink").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent))));
        Action<string> old = ShortcutViewModel.CopyText;
        string copied = null;
        ShortcutViewModel.CopyText = t => copied = t;
        try {
          Item(menu, "CopyLink").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        } finally {
          ShortcutViewModel.CopyText = old;
        }
        Assert.Equal("https://www.example.org", copied);
      });
    }

    [Fact]
    public void The_menu_elsewhere_has_no_link_items_and_from_the_keyboard_it_goes_by_the_caret() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        window.TextMenuAt = InPlain;
        Assert.Null(Item(window.BuildTextMenu(), "OpenLink"));
        window.TextMenuAt = null;
        editor.Select(InDocs, 0);
        Assert.NotNull(Item(window.BuildTextMenu(), "OpenLink"));
        editor.Select(InPlain, 0);
        Assert.Null(Item(window.BuildTextMenu(), "OpenLink"));
      });
    }

    // ---- The mouse over it ----

    [Fact]
    public void Resting_on_a_link_shows_the_tip_and_Ctrl_makes_the_pointer_a_hand() {
      RedactionBarTests.InNote(Text, "", (window, editor) => {
        Cursor Over(int index) {
          Point at = At(editor, index);
          Cursor cursor = null;
          QueryCursorEventHandler seen = (s, e) => cursor = e.Cursor;
          editor.Element.AddHandler(Mouse.QueryCursorEvent, seen, true);
          RawMouse.Move(editor.Element, at);
          editor.Element.RemoveHandler(Mouse.QueryCursorEvent, seen);
          return cursor;
        }
        RawMouse.WithCtrl(() => {
          Assert.Equal(Cursors.Hand, Over(InDocs));
          Assert.NotEqual(Cursors.Hand, Over(InPlain));
        });
        Assert.NotEqual(Cursors.Hand, Over(InDocs));
        editor.HoverAt(At(editor, InDocs));
        Assert.Equal("Ctrl+click to open", editor.ShownLinkTip);
        editor.HoverAt(At(editor, InPlain));
        Assert.Null(editor.ShownLinkTip);
      });
    }

    [Theory]
    [InlineData("comment")]
    [InlineData("snippet")]
    public void Comments_and_snippets_have_no_links(string kind) {
      LiveHighlightTests.WithGroup(f => {
        TextEditWindow window = LiveHighlightTests.Open(f, kind);
        LiveHighlightTests.Shown(window, () => {
          window.Editor.Text = Text;
          Assert.Equal("", window.Editor.LinkAt(InDocs));
        });
      });
    }
  }
}
