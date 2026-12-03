using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using MDSHO.Common;

namespace MDSHO.Helpers {

  /// <summary>
  /// Draws highlights over a text box, which can't colour parts of its own text. While text is selected, every other
  /// place with the same text gets a soft grey highlight (see <see cref="TextMatches"/>); a note's saved terms colour
  /// every match in their colour (see <see cref="NoteHighlights"/>). Only the lines on screen are drawn, so long notes
  /// stay fast; the shapes are redrawn after each change, scroll or resize.
  /// </summary>
  public sealed class TextHighlighter {
    /// <summary>The Tag of a live highlight shape.</summary>
    public const string LiveTag = "Live";
    /// <summary>The Tag of a saved colour highlight shape.</summary>
    public const string SavedTag = "Saved";
    /// <summary>The most shapes drawn at once.</summary>
    public const int MaxShapes = 500;

    /// <summary>The fill of a saved colour: see-through, so the text stays readable on light and dark notes.</summary>
    public static Color SavedColor(string name) {
      switch (name) {
        case "Yellow": return Color.FromArgb(0x80, 0xFF, 0xD8, 0x00);
        case "Green": return Color.FromArgb(0x70, 0x4C, 0xC9, 0x4C);
        case "Galazio": return Color.FromArgb(0x70, 0x4D, 0xD0, 0xE1);
        case "Blue": return Color.FromArgb(0x70, 0x4D, 0xA6, 0xFF);
        case "Pink": return Color.FromArgb(0x70, 0xFF, 0x6E, 0xB4);
        case "Orange": return Color.FromArgb(0x78, 0xFF, 0x99, 0x33);
        case "Purple": return Color.FromArgb(0x70, 0x9B, 0x6B, 0xFF);
        default: return Colors.Transparent;
      }
    }

    /// <summary>The Tag of the current line shape.</summary>
    public const string LineTag = "Line";

    /// <summary>
    /// The current line shade: 3% black on a light background, 3% white on a dark one (by its lightness; a see-through
    /// background counts by its colour), so it reads as a hint on every note colour and theme.
    /// </summary>
    public static Color CurrentLineColor(Color background) {
      double Linear(byte v) {
        double c = v / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
      }
      double lightness = 0.2126 * Linear(background.R) + 0.7152 * Linear(background.G) + 0.0722 * Linear(background.B);
      // 0.179 is where black and white text have the same contrast: above it a background counts as light.
      return lightness > 0.179 ? Color.FromArgb(8, 0, 0, 0) : Color.FromArgb(8, 255, 255, 255);
    }

    private readonly Canvas lineLayer;
    private bool currentLine;

    /// <summary>True to shade the caret's row (Highlight current line).</summary>
    public bool CurrentLine {
      get => this.currentLine;
      set {
        this.currentLine = value;
        QueueDraw();
      }
    }

    private MatchOptions options;

    /// <summary>How the selected text and the saved terms match (whole words, matching case); a change finds them again at once.</summary>
    public MatchOptions Options {
      get => this.options;
      set {
        if (value == this.options) {
          return;
        }
        this.options = value;
        this.savedMatches = null;
        Update();
      }
    }

    /// <summary>The menu swatch of a saved colour (solid).</summary>
    public static Color SwatchColor(string name) {
      Color c = SavedColor(name);
      return Color.FromRgb(c.R, c.G, c.B);
    }

    private static readonly IReadOnlyList<(int Start, int Length)> None = Array.Empty<(int Start, int Length)>();
    private static readonly IReadOnlyList<(int Start, int Length, string Color)> NoSaved = Array.Empty<(int Start, int Length, string Color)>();

    private readonly TextBox box;
    private readonly Canvas layer;
    private bool drawQueued;
    private string savedTerms = "";
    // The matches of the saved terms, found again when the text or the terms change (null = not found yet).
    private IReadOnlyList<(int Start, int Length, string Color)> savedMatches;

    /// <summary>The other places with the selected text (not the selection itself), in order.</summary>
    public IReadOnlyList<(int Start, int Length)> LiveMatches { get; private set; } = None;

    /// <summary>How many times the selected text appears, the selection included (0 when nothing is searched).</summary>
    public int MatchCount { get; private set; }

    /// <summary>Raised after <see cref="LiveMatches"/> and <see cref="MatchCount"/> change.</summary>
    public event Action Changed;

    /// <summary>The saved terms and colours (the stored value of <see cref="NoteHighlights"/>); "" for none.</summary>
    public string SavedTerms {
      get => this.savedTerms;
      set {
        this.savedTerms = value ?? "";
        this.savedMatches = null;
        QueueDraw();
      }
    }

    /// <summary>Every match of the saved terms with its colour, term by term.</summary>
    public IReadOnlyList<(int Start, int Length, string Color)> SavedMatches {
      get {
        if (this.savedMatches == null) {
          this.savedMatches = this.savedTerms.Length == 0 ? NoSaved : NoteHighlights.Matches(this.box.Text, this.savedTerms, this.options).ToList();
        }
        return this.savedMatches;
      }
    }

    public TextHighlighter(TextBox box, Canvas layer, Canvas lineLayer = null) {
      this.box = box;
      this.layer = layer;
      this.lineLayer = lineLayer;
      box.SelectionChanged += (s, e) => Update();
      box.TextChanged += (s, e) => {
        this.savedMatches = null;
        Update();
      };
      box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => QueueDraw()));
      box.SizeChanged += (s, e) => QueueDraw();
      // The highlight is made from the text colour, so it follows the note's colours and the window theme.
      // Removed when the window closes, since the descriptor would keep the text box alive.
      DependencyPropertyDescriptor foreground = DependencyPropertyDescriptor.FromProperty(Control.ForegroundProperty, typeof(TextBox));
      // The current line is made from the background, so it follows that too.
      DependencyPropertyDescriptor background = DependencyPropertyDescriptor.FromProperty(Control.BackgroundProperty, typeof(TextBox));
      EventHandler colourChanged = (s, e) => QueueDraw();
      foreground.AddValueChanged(box, colourChanged);
      background.AddValueChanged(box, colourChanged);
      box.Unloaded += (s, e) => {
        foreground.RemoveValueChanged(box, colourChanged);
        background.RemoveValueChanged(box, colourChanged);
      };
    }

    // Finds the matches of the selected text again.
    private void Update() {
      string selected = this.box.SelectedText;
      if (!TextMatches.IsSearchable(selected)) {
        this.LiveMatches = None;
        this.MatchCount = 0;
      } else {
        List<(int Start, int Length)> all = TextMatches.Find(this.box.Text, selected, this.options);
        int start = this.box.SelectionStart;
        this.MatchCount = all.Count;
        this.LiveMatches = all.Where(m => m.Start != start).ToList();
      }
      this.Changed?.Invoke();
      QueueDraw();
    }

    /// <summary>Redraws the shapes once layout has run (after a change of text, size, font or wrapping).</summary>
    public void QueueDraw() {
      if (this.drawQueued) {
        return;
      }
      this.drawQueued = true;
      // Loaded runs after layout, so the character places are known.
      this.box.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Draw));
    }

    /// <summary>How many character places the last draw asked the text box for (tests check it stays small).</summary>
    public int Lookups { get; private set; }

    private void Draw() {
      this.drawQueued = false;
      this.Lookups = 0;
      DrawCurrentLine();
      this.layer.Children.Clear();
      if ((this.LiveMatches.Count == 0 && this.SavedMatches.Count == 0) || !this.box.IsLoaded) {
        return;
      }
      (int first, int end) = VisibleRange();
      if (end <= first) {
        return;
      }
      this.layer.Clip = new RectangleGeometry(Viewport(this.layer));
      Point offset = this.box.TranslatePoint(new Point(0, 0), this.layer);
      // The saved colours first, so a live highlight shows on top of them.
      Dictionary<string, Brush> fills = new Dictionary<string, Brush>();
      foreach ((int start, int length, string color) in this.SavedMatches) {
        if (!fills.TryGetValue(color, out Brush brush)) {
          brush = fills[color] = Frozen(SavedColor(color));
        }
        AddShapes(start, length, first, end, offset, brush, null, SavedTag);
      }
      Color text = (this.box.Foreground as SolidColorBrush)?.Color ?? Colors.Black;
      // The text colour, faint: a grey wash on light and dark notes alike, which no saved colour looks like.
      Brush fill = Frozen(Color.FromArgb(0x30, text.R, text.G, text.B));
      Brush stroke = Frozen(Color.FromArgb(0x80, text.R, text.G, text.B));
      foreach ((int start, int length) in this.LiveMatches) {
        if (start >= end) {
          break;
        }
        AddShapes(start, length, first, end, offset, fill, stroke, LiveTag);
      }
    }

    // The caret's row (only that row when the text wraps), edge to edge across the text area, on its own layer under the
    // highlights. It doesn't depend on focus, so it stays while the window isn't in use.
    private void DrawCurrentLine() {
      if (this.lineLayer == null) {
        return;
      }
      this.lineLayer.Children.Clear();
      if (!this.currentLine || !this.box.IsLoaded) {
        return;
      }
      Rect caret = this.box.GetRectFromCharacterIndex(Math.Min(this.box.CaretIndex, this.box.Text.Length));
      if (caret.IsEmpty) {
        return;
      }
      Rect viewport = Viewport(this.lineLayer);
      double top = this.box.TranslatePoint(new Point(0, caret.Top), this.lineLayer).Y;
      if (top + caret.Height <= viewport.Top || top >= viewport.Bottom) {
        return;
      }
      // From the left edge to the scroll bar (over the padding too), only inside the rows on screen.
      double right = RightEdge(this.lineLayer);
      this.lineLayer.Clip = new RectangleGeometry(new Rect(0, viewport.Top, right, viewport.Height));
      Color background = (this.box.Background as SolidColorBrush)?.Color ?? Colors.White;
      Rectangle line = new Rectangle { Width = right, Height = caret.Height, Fill = Frozen(CurrentLineColor(background)), Tag = LineTag };
      Canvas.SetLeft(line, 0);
      Canvas.SetTop(line, top);
      this.lineLayer.Children.Add(line);
    }

    // The shapes of one match, when it is on screen.
    private void AddShapes(int start, int length, int first, int end, Point offset, Brush fill, Brush stroke, string tag) {
      if (start + length <= first || start >= end) {
        return;
      }
      foreach (Rect rect in RectsOf(start, length, first, end)) {
        if (this.layer.Children.Count >= MaxShapes) {
          return;
        }
        Rectangle shape = new Rectangle {
          Width = rect.Width, Height = rect.Height, Fill = fill, Stroke = stroke, StrokeThickness = stroke == null ? 0 : 1,
          RadiusX = 2, RadiusY = 2, Tag = tag, SnapsToDevicePixels = true
        };
        Canvas.SetLeft(shape, rect.X + offset.X);
        Canvas.SetTop(shape, rect.Y + offset.Y);
        this.layer.Children.Add(shape);
      }
    }

    private static Brush Frozen(Color color) {
      SolidColorBrush brush = new SolidColorBrush(color);
      brush.Freeze();
      return brush;
    }

    private (int First, int End) VisibleRange() => VisibleRange(this.box);

    /// <summary>The characters of the lines on screen of a text box: [first, end).</summary>
    internal static (int First, int End) VisibleRange(TextBox box) {
      int firstLine = box.GetFirstVisibleLineIndex();
      int lastLine = box.GetLastVisibleLineIndex();
      if (firstLine < 0) {
        return (0, 0);
      }
      int first = box.GetCharacterIndexFromLineIndex(firstLine);
      int end = lastLine >= firstLine ? box.GetCharacterIndexFromLineIndex(lastLine) + box.GetLineLength(lastLine) : box.Text.Length;
      return (Math.Max(0, first), Math.Min(box.Text.Length, end));
    }

    // One rectangle per line of the match that is on screen ([first, end) are the characters on screen), in text box
    // coordinates. Only the first and last character of each line are measured, so a long highlight stays fast.
    private IEnumerable<Rect> RectsOf(int start, int length, int first, int end) {
      string text = this.box.Text;
      int from = Math.Max(start, first);
      int to = Math.Min(Math.Min(start + length, end), text.Length);
      if (to <= from) {
        yield break;
      }
      int lastLine = this.box.GetLineIndexFromCharacterIndex(to - 1);
      for (int line = this.box.GetLineIndexFromCharacterIndex(from); line >= 0 && line <= lastLine; line++) {
        int lineStart = this.box.GetCharacterIndexFromLineIndex(line);
        int a = Math.Max(from, lineStart);
        int b = Math.Min(to, lineStart + this.box.GetLineLength(line));
        // The line break isn't coloured.
        while (b > a && (text[b - 1] == '\r' || text[b - 1] == '\n')) {
          b--;
        }
        if (b <= a) {
          continue;
        }
        Rect leading = this.box.GetRectFromCharacterIndex(a);
        Rect trailing = this.box.GetRectFromCharacterIndex(b - 1, true);
        this.Lookups += 2;
        if (leading.IsEmpty || trailing.IsEmpty) {
          continue;
        }
        yield return new Rect(new Point(Math.Min(leading.Left, trailing.Left), leading.Top), new Point(Math.Max(leading.Left, trailing.Left), Math.Max(leading.Bottom, trailing.Bottom)));
      }
    }

    private Rect Viewport(Canvas target) => Viewport(this.box, target);

    /// <summary>The part of a text box that shows text (inside the padding, not over the scroll bars), in the target's coordinates.</summary>
    internal static Rect Viewport(TextBox box, Canvas target) {
      ScrollContentPresenter presenter = Descendant<ScrollContentPresenter>(box);
      if (presenter == null || presenter.ActualWidth <= 0) {
        return new Rect(target.RenderSize);
      }
      return presenter.TransformToVisual(target).TransformBounds(new Rect(presenter.RenderSize));
    }

    // The right edge of the text box, or the left of its vertical scroll bar when one shows, in the target's coordinates.
    private double RightEdge(Canvas target) {
      ScrollBar bar = Descendant<ScrollBar>(this.box, b => b.Orientation == Orientation.Vertical && b.IsVisible && b.ActualWidth > 0);
      return bar != null ? bar.TranslatePoint(new Point(0, 0), target).X : this.box.TranslatePoint(new Point(this.box.ActualWidth, 0), target).X;
    }

    private static T Descendant<T>(DependencyObject root, Func<T, bool> match = null) where T : DependencyObject {
      for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
        DependencyObject child = VisualTreeHelper.GetChild(root, i);
        T found = child is T t && (match == null || match(t)) ? t : Descendant(child, match);
        if (found != null) {
          return found;
        }
      }
      return null;
    }
  }
}
