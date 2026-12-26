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
  internal sealed class RedactionFrames : IBackgroundRenderer {
    private static readonly Color Blue = Color.FromRgb(0x1F, 0x6F, 0xC5);
    private static readonly Pen Dashed = FramePen(new DashStyle(new double[] { 3, 2 }, 0)), Solid = FramePen(null);

    private readonly Func<int, int, IEnumerable<(int Start, int Length, bool Dashed)>> frames;

    /// <param name="frames">The frames in the lines from one place to another.</param>
    public RedactionFrames(Func<int, int, IEnumerable<(int Start, int Length, bool Dashed)>> frames) {
      this.frames = frames;
    }

    public KnownLayer Layer => KnownLayer.Background;

    public void Draw(TextView textView, DrawingContext drawingContext) {
      if (!textView.VisualLinesValid || textView.VisualLines.Count == 0) {
        return;
      }
      int first = textView.VisualLines[0].FirstDocumentLine.Offset;
      int end = textView.VisualLines[textView.VisualLines.Count - 1].LastDocumentLine.EndOffset;
      foreach ((int start, int length, bool dashed) in this.frames(first, end)) {
        TextSegment part = new TextSegment { StartOffset = start, Length = length };
        foreach (Rect at in BackgroundGeometryBuilder.GetRectsForSegment(textView, part)) {
          // On whole pixels, so the thin line is sharp.
          Rect frame = new Rect(Math.Floor(at.X) - 0.5, Math.Floor(at.Y) + 0.5, Math.Ceiling(at.Width) + 1, Math.Max(1, Math.Floor(at.Height) - 1));
          if (!dashed) {
            frame.Inflate(1, 1);
          }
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
