using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace MDSHO.Editors {

  /// <summary>
  /// Draws the selection of a text area as a text box does, in place of AvalonEdit's own: the selected text of each row
  /// as one even shade, a selected line end as a block half the text size wide after the text of its line, and nothing
  /// on a line where the selection only ends.
  /// </summary>
  internal sealed class TextBoxSelection : IBackgroundRenderer {
    private readonly TextArea area;

    private readonly Func<double> spaceWidth;

    private TextBoxSelection(TextArea area, Func<double> spaceWidth) {
      this.area = area;
      this.spaceWidth = spaceWidth;
    }

    /// <param name="area">The text area whose selection to draw.</param>
    /// <param name="spaceWidth">How wide a space is, for a block that goes on past the end of a line.</param>
    public static void Use(TextArea area, Func<double> spaceWidth) {
      TextView view = area.TextView;
      // AvalonEdit's layer of the selection has no public way out; it stays, out of sight.
      for (int i = 0; i < VisualTreeHelper.GetChildrenCount(view); i++) {
        if (VisualTreeHelper.GetChild(view, i) is UIElement layer && layer.GetType().Name == "SelectionLayer") {
          layer.Visibility = Visibility.Collapsed;
        }
      }
      view.BackgroundRenderers.Add(new TextBoxSelection(area, spaceWidth));
      area.SelectionChanged += (s, e) => {
        view.InvalidateLayer(KnownLayer.Background);
        ShadeImages(area);
      };
      view.VisualLinesChanged += (s, e) => ShadeImages(area);
    }

    // A picture would hide the shade drawn under it: a selected image gets the shade laid over it instead.
    private static void ShadeImages(TextArea area) {
      TextView view = area.TextView;
      if (!view.VisualLinesValid) {
        return;
      }
      SelectionSegment[] selected = area.Selection.IsEmpty ? Array.Empty<SelectionSegment>() : area.Selection.Segments.ToArray();
      foreach (VisualLine line in view.VisualLines) {
        foreach (InlineObjectElement image in line.Elements.OfType<InlineObjectElement>()) {
          int from = line.FirstDocumentLine.Offset + image.RelativeTextOffset;
          bool shaded = Array.Exists(selected, s => from >= s.StartOffset && from + image.DocumentLength <= s.EndOffset);
          NoteImageGenerator.Shade(image.Element, shaded ? area.SelectionBrush : null);
        }
      }
    }

    public KnownLayer Layer => KnownLayer.Background;

    public void Draw(TextView textView, DrawingContext drawingContext) {
      if (!textView.VisualLinesValid) {
        return;
      }
      if (this.area.Selection is BlockSelection block) {
        DrawBlock(block, textView, drawingContext);
        return;
      }
      if (this.area.Selection.IsEmpty) {
        return;
      }
      int start = this.area.Selection.SurroundingSegment.Offset;
      int end = this.area.Selection.SurroundingSegment.EndOffset;
      double lineEndWidth = 0.5 * (double)textView.GetValue(System.Windows.Documents.TextElement.FontSizeProperty);
      // One shape, so that where its parts touch the shade is not laid on twice.
      GeometryGroup shape = new GeometryGroup { FillRule = FillRule.Nonzero };
      foreach (VisualLine line in textView.VisualLines) {
        DocumentLine first = line.FirstDocumentLine, last = line.LastDocumentLine;
        int from = Math.Max(start, first.Offset), to = Math.Min(end, last.EndOffset);
        if (from < to) {
          foreach (Rect part in BackgroundGeometryBuilder.GetRectsForSegment(textView, new TextSegment { StartOffset = from, EndOffset = to })) {
            Add(shape, part);
          }
        }
        if (last.DelimiterLength > 0 && start <= last.EndOffset && end >= last.EndOffset + last.DelimiterLength) {
          TextLine row = line.TextLines.Last();
          Point corner = new Point(line.GetTextLineVisualXPosition(row, line.VisualLength),
            line.GetTextLineVisualYPosition(row, VisualYPosition.LineTop)) - textView.ScrollOffset;
          Add(shape, new Rect(corner, new Size(lineEndWidth, row.Height)));
        }
      }
      drawingContext.DrawGeometry(this.area.SelectionBrush, null, shape);
    }

    // The part of each line from side to side, also where the line is shorter; for a block of no width a thin line in
    // the text colour on each row, where the typing goes.
    private void DrawBlock(BlockSelection block, TextView textView, DrawingContext drawingContext) {
      // Transparent while the note doesn't have the keyboard.
      if (this.area.SelectionBrush == Brushes.Transparent) {
        return;
      }
      bool thin = block.HasNoWidth;
      double space = this.spaceWidth();
      GeometryGroup shape = new GeometryGroup { FillRule = FillRule.Nonzero };
      foreach (VisualLine line in textView.VisualLines) {
        if (!(block.RowOf(line.FirstDocumentLine.LineNumber) is BlockRow part)) {
          continue;
        }
        TextLine row = line.TextLines[0];
        double Side(BlockPlace place) => line.GetTextLineVisualXPosition(row, line.GetVisualColumn(place.Column)) + place.Spaces * space - textView.HorizontalOffset;
        double left = Side(part.From), right = thin ? left + 1 : Side(part.To);
        double top = line.GetTextLineVisualYPosition(row, VisualYPosition.LineTop) - textView.VerticalOffset;
        if (right > left) {
          Add(shape, new Rect(new Point(left, top), new Point(right, top + row.Height)));
        }
      }
      drawingContext.DrawGeometry(thin ? this.area.Caret.CaretBrush : this.area.SelectionBrush, null, shape);
    }

    // On whole units, so that rows that follow each other leave no seam.
    private static void Add(GeometryGroup shape, Rect part) {
      Rect whole = new Rect(new Point(Math.Round(part.Left), Math.Round(part.Top)), new Point(Math.Round(part.Right), Math.Round(part.Bottom)));
      shape.Children.Add(new RectangleGeometry(whole));
    }
  }
}
