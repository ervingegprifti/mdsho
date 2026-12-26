using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MDSHO.Common;
using MDSHO.Editors;

namespace MDSHO.Helpers {

  /// <summary>One paragraph mark drawn now: the character it marks, the mark, and where it is drawn (its top left, in the layer).</summary>
  public readonly record struct ParagraphMark(int Index, string Mark, Point At);

  /// <summary>
  /// Show paragraph marks (Note window only): draws · → ¶ ↵ over a note editor (see <see cref="ParagraphMarks"/>), in the
  /// colour of the window's title bar, in the text's own font and size. Like the highlights, only the lines on screen are drawn, all in one
  /// element, after layout: once per change of the text, scroll, size, font, wrapping or title bar colour. So typing in a
  /// long note stays fast.
  /// </summary>
  public sealed class TextMarkDrawer {
    private readonly INoteEditor editor;
    private readonly Canvas layer;
    private readonly Border colourSource;
    private readonly MarkVisual visual = new MarkVisual();
    private bool show;
    private bool drawQueued;

    /// <summary>The marks drawn now, in the order of the text (none while off).</summary>
    public IReadOnlyList<ParagraphMark> Drawn { get; private set; } = Array.Empty<ParagraphMark>();

    /// <summary>How many character places the last draw asked the editor for (tests check it stays small).</summary>
    public int Lookups { get; private set; }

    /// <summary>The colour of the marks: the title bar's background.</summary>
    public Color Color => (this.colourSource.Background as SolidColorBrush)?.Color ?? Colors.Gray;

    /// <summary>True to show the marks.</summary>
    public bool Show {
      get => this.show;
      set {
        this.show = value;
        QueueDraw();
      }
    }

    public TextMarkDrawer(INoteEditor editor, Canvas layer, Border colourSource) {
      this.editor = editor;
      this.layer = layer;
      this.colourSource = colourSource;
      layer.Children.Add(this.visual);
      editor.TextChanged += (s, e) => QueueDraw();
      editor.ViewChanged += (s, e) => QueueDraw();
      // The places move with the text size, font and wrapping.
      editor.LayoutChanged += (s, e) => QueueDraw();
      // The colour follows the title bar (a note's colours, the window theme). Removed when the window closes, since the
      // descriptor would keep the title bar alive.
      EventHandler changed = (s, e) => QueueDraw();
      DependencyPropertyDescriptor background = DependencyPropertyDescriptor.FromProperty(Border.BackgroundProperty, typeof(Border));
      background.AddValueChanged(colourSource, changed);
      editor.Element.Unloaded += (s, e) => background.RemoveValueChanged(colourSource, changed);
    }

    /// <summary>Redraws the marks once layout has run.</summary>
    public void QueueDraw() {
      if (this.drawQueued) {
        return;
      }
      this.drawQueued = true;
      // Loaded runs after layout, so the character places are known.
      this.editor.Element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Draw));
    }

    private void Draw() {
      this.drawQueued = false;
      this.Lookups = 0;
      // The ¶ after the longest line must be able to scroll into view.
      this.editor.RoomAfterText = this.show ? 1 + Format(ParagraphMarks.LineEnd, Brushes.Black).WidthIncludingTrailingWhitespace : 0;
      if (!this.show || !this.editor.Element.IsLoaded) {
        Publish(Array.Empty<ParagraphMark>(), null);
        return;
      }
      (int first, int end) = this.editor.VisibleRange();
      if (end <= first) {
        Publish(Array.Empty<ParagraphMark>(), null);
        return;
      }
      string text = this.editor.Text;
      Point offset = this.editor.Element.TranslatePoint(new Point(0, 0), this.layer);
      SolidColorBrush brush = new SolidColorBrush(this.Color);
      brush.Freeze();
      Dictionary<string, FormattedText> glyphs = new Dictionary<string, FormattedText>();
      FormattedText Glyph(string mark) {
        if (!glyphs.TryGetValue(mark, out FormattedText t)) {
          t = glyphs[mark] = Format(mark, brush);
        }
        return t;
      }
      List<(ParagraphMark Mark, FormattedText Text)> drawn = new List<(ParagraphMark, FormattedText)>();
      void Add(int index, string mark, double x, Rect row, bool centred) {
        FormattedText t = Glyph(mark);
        double left = centred ? x - t.WidthIncludingTrailingWhitespace / 2 : x;
        // A row made tall by an image has its letters at its foot.
        double top = row.Height > 1.5 * t.Height ? row.Bottom - t.Height : row.Top + (row.Height - t.Height) / 2;
        Point at = new Point(left + offset.X, top + offset.Y);
        drawn.Add((new ParagraphMark(index, mark, at), t));
      }
      IReadOnlyList<(int Start, int Length)> covered = this.editor.Covered(first, end);
      int bar = 0;
      foreach ((int index, string mark) in ParagraphMarks.Find(text, first, end)) {
        // None for the spaces under a bar.
        while (bar < covered.Count && covered[bar].Start + covered[bar].Length <= index) {
          bar++;
        }
        if (bar < covered.Count && covered[bar].Start <= index) {
          continue;
        }
        Rect leading = this.editor.GetRectFromCharacterIndex(index);
        this.Lookups++;
        if (leading.IsEmpty) {
          continue;
        }
        if (mark == ParagraphMarks.LineEnd) {
          Add(index, mark, leading.X + 1, leading, false);
        } else {
          Rect trailing = this.editor.GetRectFromCharacterIndex(index, true);
          this.Lookups++;
          Add(index, mark, (leading.X + trailing.X) / 2, leading, true);
        }
      }
      // The rows Wrap text broke: ↵ after the last character of every row on screen that has no line break of its own.
      if (this.editor.WrapText) {
        int firstLine = this.editor.GetFirstVisibleLineIndex();
        int lastLine = Math.Min(this.editor.GetLastVisibleLineIndex(), this.editor.LineCount - 2);
        for (int line = Math.Max(0, firstLine); line <= lastLine; line++) {
          int length = this.editor.GetLineLength(line);
          int last = this.editor.GetCharacterIndexFromLineIndex(line) + length - 1;
          if (length <= 0 || last >= text.Length || text[last] == '\r' || text[last] == '\n') {
            continue;
          }
          Rect trailing = this.editor.GetRectFromCharacterIndex(last, true);
          this.Lookups++;
          if (!trailing.IsEmpty) {
            Add(last, ParagraphMarks.Wrap, trailing.X + 1, trailing, false);
          }
        }
      }
      // In the order of the text; a ↵ after the space it may follow.
      drawn = drawn.OrderBy(d => d.Mark.Index).ThenBy(d => d.Mark.Mark == ParagraphMarks.Wrap ? 1 : 0).ToList();
      this.layer.Clip = new RectangleGeometry(this.editor.TextAreaIn(this.layer));
      Publish(drawn.Select(d => d.Mark).ToList(), drawn);
    }

    // A mark in the text's own font and size.
    private FormattedText Format(string mark, Brush brush) => new FormattedText(mark, CultureInfo.CurrentUICulture,
      FlowDirection.LeftToRight, this.editor.Typeface, this.editor.FontSize, brush, VisualTreeHelper.GetDpi(this.editor.Element).PixelsPerDip);

    private void Publish(IReadOnlyList<ParagraphMark> marks, List<(ParagraphMark Mark, FormattedText Text)> drawn) {
      this.Drawn = marks;
      this.visual.Marks = drawn;
      this.visual.InvalidateVisual();
    }

    // All the marks in one element, so thousands of marks don't make thousands of elements.
    private sealed class MarkVisual : FrameworkElement {
      public List<(ParagraphMark Mark, FormattedText Text)> Marks;

      public MarkVisual() {
        this.IsHitTestVisible = false;
      }

      protected override void OnRender(DrawingContext dc) {
        if (this.Marks == null) {
          return;
        }
        foreach ((ParagraphMark mark, FormattedText text) in this.Marks) {
          dc.DrawText(text, mark.At);
        }
      }
    }
  }
}
