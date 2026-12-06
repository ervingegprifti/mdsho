using System;
using System.Collections.Generic;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace MDSHO.Editors {

  /// <summary>
  /// Numbers the rows on screen of an AvalonEdit text view the way a text box counts its lines. Without wrapping a row
  /// is a line of the text. With wrapping, a line's rows are known once it was laid out; until then it counts as one, so
  /// a long note doesn't have to be laid out as a whole. The numbers of the rows on screen, which is all the window's
  /// helpers ask for, always follow each other.
  /// </summary>
  internal sealed class AvalonRows {
    // Up to this many lines, every line is laid out, so the count of rows is exact.
    private const int ExactUpTo = 500;

    private readonly TextView view;
    private readonly Func<bool> wraps;
    // Per line of the text: its number of rows, or 0 while not known.
    private readonly List<int> counts = new List<int>();
    // The number of the first row of each line, and after them all the number of rows; null while out of date.
    private int[] starts;

    public AvalonRows(TextView view, Func<bool> wraps) {
      this.view = view;
      this.wraps = wraps;
    }

    /// <summary>Forgets every count (the font, the width or wrapping changed).</summary>
    public void Reset() {
      this.counts.Clear();
      this.starts = null;
    }

    /// <summary>Forgets the counts of the lines a change touched, and moves the others with their lines.</summary>
    public void Changed(TextDocument document, DocumentChangeEventArgs e) {
      if (this.counts.Count == 0) {
        return;
      }
      int first = document.GetLineByOffset(e.Offset).LineNumber - 1;
      int last = document.GetLineByOffset(Math.Min(document.TextLength, e.Offset + e.InsertionLength)).LineNumber - 1;
      int added = document.LineCount - this.counts.Count;
      if (first >= this.counts.Count || first + 1 - Math.Min(0, added) > this.counts.Count) {
        Reset();
        return;
      }
      if (added > 0) {
        this.counts.InsertRange(first + 1, new int[added]);
      } else if (added < 0) {
        this.counts.RemoveRange(first + 1, -added);
      }
      for (int i = first; i <= last && i < this.counts.Count; i++) {
        this.counts[i] = 0;
      }
      this.starts = null;
    }

    public int Count() {
      if (!this.wraps()) {
        return this.view.Document.LineCount;
      }
      Update();
      return this.starts[this.starts.Length - 1];
    }

    /// <summary>The number of a line's first row.</summary>
    public int FirstRowOf(int lineNumber) {
      if (!this.wraps()) {
        return lineNumber - 1;
      }
      Update();
      return this.starts[lineNumber - 1];
    }

    /// <summary>The line a row belongs to and the row's place in it; null for a number out of range.</summary>
    public (DocumentLine Line, int Row)? Find(int row) {
      if (row < 0 || row >= Count()) {
        return null;
      }
      if (!this.wraps()) {
        return (this.view.Document.GetLineByNumber(row + 1), 0);
      }
      int at = Array.BinarySearch(this.starts, row);
      if (at < 0) {
        at = ~at - 1;
      }
      return (this.view.Document.GetLineByNumber(at + 1), row - this.starts[at]);
    }

    /// <summary>Takes the count of a line that was just laid out.</summary>
    public void Know(VisualLine line) {
      if (!this.wraps()) {
        return;
      }
      Resize();
      int i = line.FirstDocumentLine.LineNumber - 1;
      if (this.counts[i] != line.TextLines.Count) {
        this.counts[i] = line.TextLines.Count;
        this.starts = null;
      }
    }

    private void Resize() {
      if (this.counts.Count != this.view.Document.LineCount) {
        this.counts.Clear();
        this.counts.AddRange(new int[this.view.Document.LineCount]);
        this.starts = null;
      }
    }

    private void Update() {
      Resize();
      if (this.view.VisualLinesValid) {
        foreach (VisualLine line in this.view.VisualLines) {
          Know(line);
        }
      }
      if (this.counts.Count <= ExactUpTo && this.view.ActualWidth > 0) {
        for (int i = 0; i < this.counts.Count; i++) {
          if (this.counts[i] == 0) {
            Know(this.view.GetOrConstructVisualLine(this.view.Document.GetLineByNumber(i + 1)));
          }
        }
      }
      if (this.starts == null) {
        this.starts = new int[this.counts.Count + 1];
        for (int i = 0; i < this.counts.Count; i++) {
          this.starts[i + 1] = this.starts[i] + Math.Max(1, this.counts[i]);
        }
      }
    }
  }
}
