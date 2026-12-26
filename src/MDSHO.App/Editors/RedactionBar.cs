using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using MDSHO.Core;

namespace MDSHO.Editors {

  /// <summary>
  /// Puts a bar in place of each redacted word when a line of a note is laid out, so the word itself is never drawn.
  /// </summary>
  internal sealed class RedactionBarGenerator : VisualLineElementGenerator {
    // The one length of all bars, in letters.
    private const int Letters = 8;
    // Room kept right of a bar for the caret.
    private const double CaretRoom = 2;

    private readonly TextEditor box;
    private readonly Func<Typeface> typeface;
    private readonly Func<double> room;
    private readonly Func<int, int, bool> selected;
    // The bars of the line being laid out.
    private IReadOnlyList<(int Start, int Length)> line = Array.Empty<(int, int)>();

    public RedactionBarGenerator(TextEditor box, Func<Typeface> typeface, Func<double> room, Func<int, int, bool> selected) {
      this.box = box;
      this.typeface = typeface;
      this.room = room;
      this.selected = selected;
    }

    public IReadOnlyList<string> Words { get; set; } = Array.Empty<string>();

    public bool ShowWords { get; set; }

    public bool SameLength { get; set; } = true;

    private bool Off => this.ShowWords || this.Words.Count == 0;

    /// <summary>The covered parts of a line, as places in the whole text. A match never crosses a line end.</summary>
    public IReadOnlyList<(int Start, int Length)> In(DocumentLine line) {
      if (this.Off || line.Length == 0) {
        return Array.Empty<(int, int)>();
      }
      IReadOnlyList<(int Start, int Length)> found = NoteRedactions.Find(this.box.Document.GetText(line), this.Words);
      return found.Count == 0 ? found : found.Select(b => (b.Start + line.Offset, b.Length)).ToList();
    }

    /// <summary>
    /// The places of some words in the lines from one place to another, as places in the whole text; with
    /// <paramref name="covered"/> none while the words show.
    /// </summary>
    public IReadOnlyList<(int Start, int Length)> Between(int first, int end, IReadOnlyList<string> words, bool covered) {
      TextDocument document = this.box.Document;
      if (words.Count == 0 || (covered && this.ShowWords)) {
        return Array.Empty<(int, int)>();
      }
      int from = document.GetLineByOffset(Math.Clamp(first, 0, document.TextLength)).Offset;
      int to = document.GetLineByOffset(Math.Clamp(end, 0, document.TextLength)).EndOffset;
      return NoteRedactions.Find(document.GetText(from, to - from), words).Select(b => (b.Start + from, b.Length)).ToList();
    }

    /// <summary>The bars of a line with their widths.</summary>
    public IEnumerable<(int Start, int Length, double Width)> BarsIn(DocumentLine line) {
      return In(line).Select(b => (b.Start, b.Length, WidthOf(b.Start, b.Length)));
    }

    /// <summary>The end of the bar a place is inside of, else the place.</summary>
    public int PastBar(int index) => At(index) is (int start, int length) ? start + length : index;

    /// <summary>The start of the bar a place is inside of, else the place.</summary>
    public int BeforeBar(int index) => At(index)?.Start ?? index;

    private (int Start, int Length)? At(int index) {
      if (this.Off) {
        return null;
      }
      foreach ((int start, int length) in In(this.box.Document.GetLineByOffset(index))) {
        if (start < index && index < start + length) {
          return (start, length);
        }
      }
      return null;
    }

    public override void StartGeneration(ITextRunConstructionContext context) {
      base.StartGeneration(context);
      this.line = In(context.VisualLine.FirstDocumentLine);
      this.next = 0;
      // A brush that can still change gets slower with every bar drawn with it.
      this.fill = (Brush)this.box.Foreground?.GetCurrentValueAsFrozen();
    }

    public override void FinishGeneration() {
      base.FinishGeneration();
      this.line = Array.Empty<(int, int)>();
    }

    // The bar to start looking from: a line is gone through from its start to its end.
    private int next;
    private Brush fill;

    public override int GetFirstInterestedOffset(int startOffset) {
      while (this.next < this.line.Count && this.line[this.next].Start < startOffset) {
        this.next++;
      }
      return this.next < this.line.Count ? this.line[this.next].Start : -1;
    }

    public override VisualLineElement ConstructElement(int offset) {
      if (this.next >= this.line.Count || this.line[this.next].Start != offset) {
        return null;
      }
      (int start, int length) = this.line[this.next];
      TextView view = CurrentContext.TextView;
      int lineEnd = CurrentContext.VisualLine.FirstDocumentLine.EndOffset;
      // As letters: a line wraps at the spaces around a bar, not between a bar and the letters or signs it touches.
      bool breaksBefore = start == CurrentContext.VisualLine.FirstDocumentLine.Offset || IsGap(start - 1)
        || (this.next > 0 && this.line[this.next - 1].Start + this.line[this.next - 1].Length == start);
      bool breaksAfter = start + length >= lineEnd || IsGap(start + length)
        || (this.next + 1 < this.line.Count && this.line[this.next + 1].Start == start + length);
      return new RedactionBar(length, WidthOf(start, length), view.DefaultLineHeight, view.DefaultBaseline,
        this.fill, this.selected(start, length), breaksBefore, breaksAfter);
    }

    private bool IsGap(int offset) {
      char c = this.box.Document.GetCharAt(offset);
      return char.IsWhiteSpace(c) || c == NoteImageText.Marker || (c >= '\uE000' && c <= '\uE0FF');
    }

    // ---- Widths ----

    private (Typeface Typeface, double Size, double Dpi) measuredFor;
    private double letterWidth;

    private double WidthOf(int start, int length) {
      double width = this.SameLength ? Letters * LetterWidth() : Measure(this.box.Document.GetText(start, length));
      double room = this.box.WordWrap ? this.room() - CaretRoom : 0;
      return room > 0 ? Math.Min(width, room) : width;
    }

    private double LetterWidth() {
      (Typeface, double, double) now = (this.typeface(), this.box.FontSize, VisualTreeHelper.GetDpi(this.box).PixelsPerDip);
      if (!now.Equals(this.measuredFor)) {
        this.measuredFor = now;
        this.letterWidth = Measure("0");
      }
      return this.letterWidth;
    }

    private double Measure(string text) {
      return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, this.typeface(), this.box.FontSize,
        Brushes.Black, VisualTreeHelper.GetDpi(this.box).PixelsPerDip).WidthIncludingTrailingWhitespace;
    }
  }

  /// <summary>
  /// The bar over a redacted word: one step for the caret, solid in the text colour, and thinner while selected, so the
  /// selection shows around it.
  /// </summary>
  public sealed class RedactionBar : VisualLineElement {
    /// <summary>How high a bar is, of the height of its row; selected and not.</summary>
    private const double Part = 16.0 / 18, SelectedPart = 10.0 / 18;
    private const double Corner = 1;

    private readonly double rowHeight;
    private readonly double baseline;
    private readonly bool breaksBefore;
    private readonly bool breaksAfter;

    internal RedactionBar(int length, double width, double rowHeight, double baseline, Brush fill, bool selected, bool breaksBefore, bool breaksAfter)
      : base(1, length) {
      this.Width = width;
      this.rowHeight = rowHeight;
      this.baseline = baseline;
      this.Fill = fill;
      this.IsSelected = selected;
      this.breaksBefore = breaksBefore;
      this.breaksAfter = breaksAfter;
    }

    public double Width { get; }

    /// <summary>The height drawn; the bar takes the whole row.</summary>
    public double Height => this.rowHeight * (this.IsSelected ? SelectedPart : Part);

    public Brush Fill { get; }

    public bool IsSelected { get; }

    public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context) => new Run(this, this.TextRunProperties);

    private sealed class Run : TextEmbeddedObject {
      private readonly RedactionBar bar;

      public Run(RedactionBar bar, TextRunProperties properties) {
        this.bar = bar;
        this.Properties = properties;
      }

      public override TextRunProperties Properties { get; }

      public override CharacterBufferReference CharacterBufferReference => new CharacterBufferReference();

      public override int Length => 1;

      public override LineBreakCondition BreakBefore => this.bar.breaksBefore ? LineBreakCondition.BreakPossible : LineBreakCondition.BreakRestrained;

      public override LineBreakCondition BreakAfter => this.bar.breaksAfter ? LineBreakCondition.BreakPossible : LineBreakCondition.BreakRestrained;

      public override bool HasFixedSize => true;

      public override TextEmbeddedObjectMetrics Format(double remainingParagraphWidth) {
        return new TextEmbeddedObjectMetrics(this.bar.Width, this.bar.rowHeight, this.bar.baseline);
      }

      public override Rect ComputeBoundingBox(bool rightToLeft, bool sideways) {
        return new Rect(0, -this.bar.baseline, this.bar.Width, this.bar.rowHeight);
      }

      public override void Draw(DrawingContext drawingContext, Point origin, bool rightToLeft, bool sideways) {
        double top = origin.Y - this.bar.baseline + (this.bar.rowHeight - this.bar.Height) / 2;
        drawingContext.DrawRoundedRectangle(this.bar.Fill, null, new Rect(origin.X, top, this.bar.Width, this.bar.Height), Corner, Corner);
      }
    }
  }
}
