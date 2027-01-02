using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using MDSHO.Core;

namespace MDSHO.Editors {

  /// <summary>The links of a note: underlined web addresses that open with Ctrl and a click.</summary>
  public sealed partial class AvalonNoteEditor {
    /// <summary>What the pointer's tip says over a link.</summary>
    public const string LinkTip = "Ctrl+click to open";

    private ToolTip linkTip;
    // The link the left button went down on with Ctrl held; it opens when the button goes up on it.
    private string pressedLink;

    public event Action<string> LinkClicked;

    /// <summary>The tip over a link while it shows, else null.</summary>
    public string ShownLinkTip => this.linkTip?.IsOpen == true ? this.linkTip.Content as string : null;

    public string LinkAt(int index) {
      TextDocument document = this.box.Document;
      if (index < 0 || index >= document.TextLength) {
        return "";
      }
      foreach ((int start, int length) in LinksIn(document.GetLineByOffset(index))) {
        if (start <= index && index < start + length) {
          return NoteLinks.AddressOf(document.GetText(start, length));
        }
      }
      return "";
    }

    // The links of a line, as places in the whole text. One with a redacted part is left out, so it gives nothing away.
    private IEnumerable<(int Start, int Length)> LinksIn(DocumentLine line) {
      IReadOnlyList<(int Start, int Length)> links = NoteLinks.Find(this.box.Document.GetText(line));
      if (links.Count == 0) {
        return links;
      }
      IReadOnlyList<(int Start, int Length)> bars = this.bars.In(line);
      return links.Select(l => (Start: l.Start + line.Offset, l.Length))
        .Where(l => !bars.Any(b => b.Start < l.Start + l.Length && l.Start < b.Start + b.Length));
    }

    private string LinkAt(Point at) => LinkAt(GetCharacterIndexFromPoint(at, false));

    private void UseLinks() {
      this.view.LineTransformers.Add(new Underlines(this));
      this.box.PreviewMouseLeftButtonDown += (s, e) => {
        this.pressedLink = null;
        if (this.LinkClicked == null || Keyboard.Modifiers != ModifierKeys.Control || OnScrollBar(e.OriginalSource as DependencyObject)) {
          return;
        }
        string link = LinkAt(e.GetPosition(this.box));
        if (link.Length > 0) {
          // A double click opens it once.
          this.pressedLink = e.ClickCount == 1 ? link : null;
          e.Handled = true;
        }
      };
      this.box.PreviewMouseLeftButtonUp += (s, e) => {
        string link = this.pressedLink;
        this.pressedLink = null;
        if (link != null && LinkAt(e.GetPosition(this.box)) == link) {
          e.Handled = true;
          this.LinkClicked?.Invoke(link);
        }
      };
      // The text area picks a pointer too, so this looks at it last.
      this.box.AddHandler(Mouse.QueryCursorEvent, new QueryCursorEventHandler((s, e) => {
        if (this.LinkClicked != null && Keyboard.Modifiers == ModifierKeys.Control && Mouse.LeftButton == MouseButtonState.Released
          && !OnScrollBar(e.OriginalSource as DependencyObject) && LinkAt(e.GetPosition(this.box)).Length > 0) {
          e.Cursor = Cursors.Hand;
          e.Handled = true;
        }
      }), true);
      this.area.PreviewKeyDown += (s, e) => PointerMayChange(e);
      this.area.PreviewKeyUp += (s, e) => PointerMayChange(e);
      this.box.MouseHover += (s, e) => HoverAt(e.GetPosition(this.box));
      this.box.MouseHoverStopped += (s, e) => HideLinkTip();
      this.box.MouseLeave += (s, e) => HideLinkTip();
      this.box.PreviewMouseDown += (s, e) => HideLinkTip();
      this.box.Unloaded += (s, e) => HideLinkTip();
    }

    private static void PointerMayChange(KeyEventArgs e) {
      if (!e.IsRepeat && (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)) {
        Mouse.UpdateCursor();
      }
    }

    /// <summary>The mouse rests at a point of the editor.</summary>
    public void HoverAt(Point at) {
      HideLinkTip();
      if (this.LinkClicked == null || LinkAt(at).Length == 0) {
        return;
      }
      this.linkTip ??= new ToolTip { Content = LinkTip, PlacementTarget = this.box };
      this.linkTip.IsOpen = true;
    }

    private void HideLinkTip() {
      if (this.linkTip != null) {
        this.linkTip.IsOpen = false;
      }
    }

    // Underlines the links when a line is laid out.
    private sealed class Underlines : DocumentColorizingTransformer {
      private readonly AvalonNoteEditor editor;

      public Underlines(AvalonNoteEditor editor) {
        this.editor = editor;
      }

      protected override void ColorizeLine(DocumentLine line) {
        foreach ((int start, int length) in this.editor.LinksIn(line)) {
          ChangeLinePart(start, start + length, e => e.TextRunProperties.SetTextDecorations(TextDecorations.Underline));
        }
      }
    }
  }
}
