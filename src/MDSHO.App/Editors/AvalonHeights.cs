using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace MDSHO.Editors {

  /// <summary>
  /// Works out the height of every line, so the scroll bar is as steady as a text box's. AvalonEdit only knows the
  /// heights of lines it has shown and guesses one row for the others; here the others are laid out too, in short turns
  /// while the app is free, and the view stays on the same text meanwhile.
  /// </summary>
  internal sealed class AvalonHeights {
    // A turn right after layout is long enough for a note of usual size to be done in it.
    private const int FirstTurnMs = 60, TurnMs = 15;
    // Laid out lines are kept until the end of a turn, and AvalonEdit searches them one by one.
    private const int MostPerTurn = 400;
    // A change of more lines than this is simply a reason to go through all of them again.
    private const int FewLines = 200;

    private readonly NoteTextEditor box;
    private readonly TextView view;
    private readonly Action<VisualLine> laidOut;
    private readonly Func<Action> hold;
    private readonly Func<DocumentLine, IEnumerable<(int Start, int Length, double Width)>> bars;
    private readonly Queue<DocumentLine> changed = new Queue<DocumentLine>();
    // The next line of a pass over all lines; null when none is under way.
    private DocumentLine next;
    private bool all;
    private bool queued;

    public AvalonHeights(NoteTextEditor box, Action<VisualLine> laidOut, Func<Action> hold,
        Func<DocumentLine, IEnumerable<(int Start, int Length, double Width)>> bars) {
      this.box = box;
      this.view = box.View;
      this.laidOut = laidOut;
      this.hold = hold;
      this.bars = bars;
    }

    /// <summary>Every line's height may have changed (the text was opened, or the font, width or wrapping changed).</summary>
    public void All() {
      this.all = true;
      this.changed.Clear();
      Queue(DispatcherPriority.Loaded);
    }

    /// <summary>The lines a change of the text touched, which may be far from what is on screen.</summary>
    public void Changed(TextDocument document, DocumentChangeEventArgs e) {
      DocumentLine line = document.GetLineByOffset(e.Offset);
      int last = document.GetLineByOffset(Math.Min(document.TextLength, e.Offset + e.InsertionLength)).LineNumber;
      if (last - line.LineNumber >= FewLines) {
        All();
        return;
      }
      for (; line != null && line.LineNumber <= last; line = line.NextLine) {
        this.changed.Enqueue(line);
      }
      Queue(DispatcherPriority.Loaded);
    }

    private void Queue(DispatcherPriority priority) {
      if (this.queued || !this.box.IsLoaded) {
        return;
      }
      this.queued = true;
      this.box.Dispatcher.BeginInvoke(priority, new Action(() => Turn(priority == DispatcherPriority.Loaded ? FirstTurnMs : TurnMs)));
    }

    private bool Pending => this.all || this.next != null || this.changed.Count > 0;

    private void Turn(int milliseconds) {
      this.queued = false;
      // Without a place on screen there is nothing to measure against; the next size or load starts again.
      if (!this.box.IsLoaded || this.view.ActualWidth <= 0) {
        return;
      }
      if (!this.view.VisualLinesValid) {
        this.box.UpdateLayout();
        this.view.EnsureVisualLines();
      }
      // Others lay out lines too (see AvalonRows); the view only takes their heights when it measures again.
      Action showAgain = this.hold();
      if (HeightIsStale()) {
        Measure();
        showAgain?.Invoke();
      }
      if (this.all) {
        this.all = false;
        this.next = this.box.Document.GetLineByNumber(1);
      }
      // The text at the top of the view, to stay there.
      double offset = this.view.ScrollOffset.Y;
      DocumentLine top = this.view.GetDocumentLineByVisualTop(offset);
      double within = top == null ? 0 : offset - this.view.GetVisualTopByDocumentLine(top.LineNumber);
      double height = this.view.DocumentHeight;
      showAgain = this.hold();

      this.box.View.UseTextBoxTabs();
      Fit fit = new Fit(this.box, this.view, this.bars);
      Stopwatch time = Stopwatch.StartNew();
      int built = 0;
      while (built < MostPerTurn && time.ElapsedMilliseconds < milliseconds && Take() is DocumentLine line) {
        // A line on screen is laid out already, and one that fits in a row is rightly taken for one.
        if (this.view.GetVisualLine(line.LineNumber) != null || (IsOneRowHigh(line) && fit.InOneRow(line))) {
          continue;
        }
        this.laidOut(this.view.GetOrConstructVisualLine(line));
        built++;
      }
      if (built > 0) {
        bool moved = Math.Abs(this.view.DocumentHeight - height) > 0.01;
        // Lets go of the lines laid out, and shows the new height.
        Measure();
        if (moved) {
          if (top != null && !top.IsDeleted) {
            this.box.ScrollToVerticalOffset(this.view.GetVisualTopByDocumentLine(top.LineNumber) + within);
            this.box.UpdateLayout();
          }
          showAgain?.Invoke();
        }
      }
      if (Pending) {
        Queue(DispatcherPriority.Background);
      }
    }

    private bool HeightIsStale() => Math.Abs(this.view.DocumentHeight - ((IScrollInfo)this.view).ExtentHeight) > 0.5;

    private void Measure() {
      this.view.Redraw();
      this.box.UpdateLayout();
    }

    private DocumentLine Take() {
      while (this.changed.Count > 0) {
        DocumentLine line = this.changed.Dequeue();
        if (!line.IsDeleted) {
          return line;
        }
      }
      if (this.next == null) {
        return null;
      }
      if (this.next.IsDeleted) {
        this.next = this.box.Document.GetLineByNumber(1);
      }
      DocumentLine taken = this.next;
      this.next = taken.NextLine;
      return taken;
    }

    // True when AvalonEdit holds one row as the line's height, as it does for a line it never laid out.
    private bool IsOneRowHigh(DocumentLine line) {
      double top = this.view.GetVisualTopByDocumentLine(line.LineNumber);
      double bottom = line.NextLine == null ? this.view.DocumentHeight : this.view.GetVisualTopByDocumentLine(line.LineNumber + 1);
      return Math.Abs(bottom - top - this.view.DefaultLineHeight) < 0.01;
    }

    // Tells from the widths of its letters that a line needs no wrapping, which is much faster than laying it out.
    private sealed class Fit {
      private readonly TextDocument document;
      private readonly GlyphTypeface glyphs;
      private readonly double size;
      private readonly double room;
      private readonly bool wraps;
      private readonly Func<DocumentLine, IEnumerable<(int Start, int Length, double Width)>> bars;

      public Fit(TextEditor box, TextView view, Func<DocumentLine, IEnumerable<(int Start, int Length, double Width)>> bars) {
        this.bars = bars;
        this.document = box.Document;
        this.size = box.FontSize;
        this.wraps = box.WordWrap;
        // Short of the full width, to be sure.
        this.room = view.ActualWidth - this.size;
        new Typeface(box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch).TryGetGlyphTypeface(out this.glyphs);
      }

      public bool InOneRow(DocumentLine line) {
        if (this.glyphs == null) {
          return false;
        }
        double width = 0, tab = 4 * this.size;
        using IEnumerator<(int Start, int Length, double Width)> bar = this.bars(line).GetEnumerator();
        bool more = bar.MoveNext();
        for (int i = line.Offset; i < line.EndOffset; i++) {
          if (more && i == bar.Current.Start) {
            // A bar over a redacted word.
            width += bar.Current.Width;
            i += bar.Current.Length - 1;
            more = bar.MoveNext();
            if (this.wraps && width > this.room) {
              return false;
            }
            continue;
          }
          char c = this.document.GetCharAt(i);
          if (c == '\t') {
            width = (Math.Floor(width / tab) + 1) * tab;
          } else if (this.glyphs.CharacterToGlyphMap.TryGetValue(c, out ushort glyph)) {
            width += this.glyphs.AdvanceWidths[glyph] * this.size;
          } else {
            // A letter from another font may make the row taller.
            return false;
          }
          if (this.wraps && width > this.room) {
            return false;
          }
        }
        return true;
      }
    }
  }
}
