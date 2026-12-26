using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace MDSHO.Editors {

  /// <summary>
  /// Blue frames in a note: dashed around the redacted words while they show, solid around the bars of the word the
  /// mouse is on in the list. Only the lines on screen are drawn.
  /// </summary>
  internal sealed class RedactionFrames : UIElement, IBackgroundRenderer {
    private static readonly Color Blue = Color.FromRgb(0x1F, 0x6F, 0xC5);
    private static readonly Pen Dashed = FramePen(new DashStyle(new double[] { 3, 2 }, 0)), Solid = FramePen(null);

    private readonly Func<int, int, IEnumerable<(int Start, int Length, bool Dashed)>> frames;
    private readonly TextView view;

    /// <summary>Draws the dashed frames behind the text and, as a layer of its own, the solid ones over the bars.</summary>
    /// <param name="view">Where the text shows.</param>
    /// <param name="frames">The frames in the lines from one place to another.</param>
    public RedactionFrames(TextView view, Func<int, int, IEnumerable<(int Start, int Length, bool Dashed)>> frames) {
      this.view = view;
      this.frames = frames;
      this.IsHitTestVisible = false;
      view.BackgroundRenderers.Add(this);
      view.InsertLayer(this, KnownLayer.Text, LayerInsertionPosition.Above);
      view.VisualLinesChanged += (s, e) => InvalidateVisual();
      view.ScrollOffsetChanged += (s, e) => InvalidateVisual();
    }

    public KnownLayer Layer => KnownLayer.Background;

    public void Draw(TextView textView, DrawingContext drawingContext) => Draw(textView, drawingContext, true);

    protected override void OnRender(DrawingContext drawingContext) => Draw(this.view, drawingContext, false);

    private void Draw(TextView textView, DrawingContext drawingContext, bool wanted) {
      if (!textView.VisualLinesValid || textView.VisualLines.Count == 0) {
        return;
      }
      int first = textView.VisualLines[0].FirstDocumentLine.Offset;
      int end = textView.VisualLines[textView.VisualLines.Count - 1].LastDocumentLine.EndOffset;
      foreach ((int start, int length, bool dashed) in this.frames(first, end)) {
        if (dashed != wanted) {
          continue;
        }
        TextSegment part = new TextSegment { StartOffset = start, Length = length };
        foreach (Rect at in BackgroundGeometryBuilder.GetRectsForSegment(textView, part)) {
          // On whole pixels, so the thin line is sharp.
          Rect frame = new Rect(Math.Floor(at.X) - 0.5, Math.Floor(at.Y) + 0.5, Math.Ceiling(at.Width) + 1, Math.Max(1, Math.Floor(at.Height) - 1));
          if (!dashed) {
            frame.Inflate(1, 1);
          }
          // Nothing left of or above the text is drawn, so a frame at its edge moves in to stay whole.
          double edge = (dashed ? Dashed : Solid).Thickness / 2;
          frame = new Rect(new Point(Math.Max(edge - textView.HorizontalOffset, frame.Left), Math.Max(edge - textView.VerticalOffset, frame.Top)), frame.BottomRight);
          drawingContext.DrawRoundedRectangle(null, dashed ? Dashed : Solid, frame, 1.5, 1.5);
        }
      }
    }

    private static Pen FramePen(DashStyle dash) {
      Pen pen = new Pen(new SolidColorBrush(Blue), dash == null ? 2 : 1);
      if (dash != null) {
        pen.DashStyle = dash;
        pen.DashCap = PenLineCap.Flat;
      }
      pen.Freeze();
      return pen;
    }
  }
}
