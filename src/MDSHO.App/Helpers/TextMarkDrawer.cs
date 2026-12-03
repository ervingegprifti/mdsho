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

namespace MDSHO.Helpers {

  /// <summary>One paragraph mark drawn now: the character it marks, the mark, and where it is drawn (its top left, in the layer).</summary>
  public readonly record struct ParagraphMark(int Index, string Mark, Point At);

  /// <summary>
  /// Show paragraph marks (Note window only): draws · → ¶ ↵ over a text box (see <see cref="ParagraphMarks"/>), in the
  /// colour of the window's title bar, in the text's own font and size. Like the highlights, only the lines on screen are drawn, all in one
  /// element, after layout: once per change of the text, scroll, size, font, wrapping or title bar colour. So typing in a
  /// long note stays fast.
  /// </summary>
  public sealed class TextMarkDrawer {
    private readonly TextBox box;
    private readonly Canvas layer;
    private readonly Border colourSource;
    private readonly MarkVisual visual = new MarkVisual();
    private bool show;
    private bool drawQueued;

    /// <summary>The marks drawn now, in the order of the text (none while off).</summary>
    public IReadOnlyList<ParagraphMark> Drawn { get; private set; } = Array.Empty<ParagraphMark>();

    /// <summary>How many character places the last draw asked the text box for (tests check it stays small).</summary>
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

    public TextMarkDrawer(TextBox box, Canvas layer, Border colourSource) {
      this.box = box;
      this.layer = layer;
      this.colourSource = colourSource;
      layer.Children.Add(this.visual);
      box.TextChanged += (s, e) => QueueDraw();
      box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => QueueDraw()));
      box.SizeChanged += (s, e) => QueueDraw();
      // The places move with the text size, font and wrapping; the colour follows the title bar (a note's colours, the
      // window theme). Removed when the window closes, since the descriptors would keep the text box alive.
      EventHandler changed = (s, e) => QueueDraw();
      var watched = new List<(DependencyPropertyDescriptor Property, DependencyObject Target)> {
        (DependencyPropertyDescriptor.FromProperty(Control.FontSizeProperty, typeof(TextBox)), box),
        (DependencyPropertyDescriptor.FromProperty(Control.FontFamilyProperty, typeof(TextBox)), box),
        (DependencyPropertyDescriptor.FromProperty(Control.FontWeightProperty, typeof(TextBox)), box),
        (DependencyPropertyDescriptor.FromProperty(TextBox.TextWrappingProperty, typeof(TextBox)), box),
        (DependencyPropertyDescriptor.FromProperty(Border.BackgroundProperty, typeof(Border)), colourSource)
      };
      foreach (var (property, target) in watched) {
        property.AddValueChanged(target, changed);
      }
      box.Unloaded += (s, e) => {
        foreach (var (property, target) in watched) {
          property.RemoveValueChanged(target, changed);
        }
      };
    }

    /// <summary>Redraws the marks once layout has run.</summary>
    public void QueueDraw() {
      if (this.drawQueued) {
        return;
      }
      this.drawQueued = true;
      // Loaded runs after layout, so the character places are known.
      this.box.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Draw));
    }

    private void Draw() {
      this.drawQueued = false;
      this.Lookups = 0;
      if (!this.show || !this.box.IsLoaded) {
        Publish(Array.Empty<ParagraphMark>(), null);
        return;
      }
      (int first, int end) = TextHighlighter.VisibleRange(this.box);
      if (end <= first) {
        Publish(Array.Empty<ParagraphMark>(), null);
        return;
      }
      string text = this.box.Text;
      Point offset = this.box.TranslatePoint(new Point(0, 0), this.layer);
      double pixelsPerDip = VisualTreeHelper.GetDpi(this.box).PixelsPerDip;
      Typeface typeface = new Typeface(this.box.FontFamily, this.box.FontStyle, this.box.FontWeight, this.box.FontStretch);
      SolidColorBrush brush = new SolidColorBrush(this.Color);
      brush.Freeze();
      Dictionary<string, FormattedText> glyphs = new Dictionary<string, FormattedText>();
      FormattedText Glyph(string mark) {
        if (!glyphs.TryGetValue(mark, out FormattedText t)) {
          t = glyphs[mark] = new FormattedText(mark, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, this.box.FontSize, brush, pixelsPerDip);
        }
        return t;
      }
      List<(ParagraphMark Mark, FormattedText Text)> drawn = new List<(ParagraphMark, FormattedText)>();
      void Add(int index, string mark, double x, Rect row, bool centred) {
        FormattedText t = Glyph(mark);
        double left = centred ? x - t.WidthIncludingTrailingWhitespace / 2 : x;
        Point at = new Point(left + offset.X, row.Top + (row.Height - t.Height) / 2 + offset.Y);
        drawn.Add((new ParagraphMark(index, mark, at), t));
      }
      foreach ((int index, string mark) in ParagraphMarks.Find(text, first, end)) {
        Rect leading = this.box.GetRectFromCharacterIndex(index);
        this.Lookups++;
        if (leading.IsEmpty) {
          continue;
        }
        if (mark == ParagraphMarks.LineEnd) {
          Add(index, mark, leading.X + 1, leading, false);
        } else {
          Rect trailing = this.box.GetRectFromCharacterIndex(index, true);
          this.Lookups++;
          Add(index, mark, (leading.X + trailing.X) / 2, leading, true);
        }
      }
      // The rows Wrap text broke: ↵ after the last character of every row on screen that has no line break of its own.
      if (this.box.TextWrapping != TextWrapping.NoWrap) {
        int firstLine = this.box.GetFirstVisibleLineIndex();
        int lastLine = Math.Min(this.box.GetLastVisibleLineIndex(), this.box.LineCount - 2);
        for (int line = Math.Max(0, firstLine); line <= lastLine; line++) {
          int length = this.box.GetLineLength(line);
          int last = this.box.GetCharacterIndexFromLineIndex(line) + length - 1;
          if (length <= 0 || last >= text.Length || text[last] == '\r' || text[last] == '\n') {
            continue;
          }
          Rect trailing = this.box.GetRectFromCharacterIndex(last, true);
          this.Lookups++;
          if (!trailing.IsEmpty) {
            Add(last, ParagraphMarks.Wrap, trailing.X + 1, trailing, false);
          }
        }
      }
      // In the order of the text; a ↵ after the space it may follow.
      drawn = drawn.OrderBy(d => d.Mark.Index).ThenBy(d => d.Mark.Mark == ParagraphMarks.Wrap ? 1 : 0).ToList();
      this.layer.Clip = new RectangleGeometry(TextHighlighter.Viewport(this.box, this.layer));
      Publish(drawn.Select(d => d.Mark).ToList(), drawn);
    }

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
