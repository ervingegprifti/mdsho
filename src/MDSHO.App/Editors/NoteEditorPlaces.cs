using System;
using System.Windows;

namespace MDSHO.Editors {

  /// <summary>Places in the text of any <see cref="INoteEditor"/>, worked out from its lines and rectangles.</summary>
  public static class NoteEditorPlaces {

    /// <summary>The selected text to look for in the text; "" for a block over several lines, which is no piece of the text.</summary>
    public static string SelectedPiece(this INoteEditor editor) => editor.BlockRows > 1 ? "" : editor.SelectedText;

    /// <summary>The characters of the lines on screen: [first, end).</summary>
    public static (int First, int End) VisibleRange(this INoteEditor editor) {
      int firstLine = editor.GetFirstVisibleLineIndex();
      int lastLine = editor.GetLastVisibleLineIndex();
      if (firstLine < 0) {
        return (0, 0);
      }
      int length = editor.Text.Length;
      int first = editor.GetCharacterIndexFromLineIndex(firstLine);
      int end = lastLine >= firstLine ? editor.GetCharacterIndexFromLineIndex(lastLine) + editor.GetLineLength(lastLine) : length;
      return (Math.Max(0, first), Math.Min(length, end));
    }

    /// <summary>
    /// The caret position nearest to <paramref name="at"/> (in the editor's coordinates): the point is moved into the
    /// text area first, so the padding left of a line gives its start, right of it its end, above the text the first line
    /// on screen and below it the last one, at the same x.
    /// </summary>
    public static int CaretAt(this INoteEditor editor, Point at) => editor.CaretPlaceAt(at).Index;

    /// <summary>
    /// <see cref="CaretAt"/>, and whether that is the end of a wrapped row: the same place as the start of the next row,
    /// where the caret then shows at the end of the row (see <see cref="INoteEditor.ShowCaretAtRowEnd"/>).
    /// </summary>
    public static (int Index, bool RowEnd) CaretPlaceAt(this INoteEditor editor, Point at) {
      string text = editor.Text;
      if (text.Length == 0) {
        return (0, false);
      }
      Rect area = editor.TextAreaIn(editor.Element);
      // Just inside the edges, so the point is on a line on screen.
      Point p = new Point(Clamp(at.X, area.Left + 1, area.Right - 1), Clamp(at.Y, area.Top + 1, area.Bottom - 1));
      int index = editor.GetCharacterIndexFromPoint(p, true);
      if (index < 0) {
        return (text.Length, false);
      }
      // The end of the text is a place of its own: an empty last line.
      index = Math.Min(index, text.Length);
      int line = editor.GetLineIndexFromCharacterIndex(index);
      int caret = index;
      if (index < text.Length) {
        // Past the middle of the character: after it.
        Rect leading = editor.GetRectFromCharacterIndex(index);
        Rect trailing = editor.GetRectFromCharacterIndex(index, true);
        if (!leading.IsEmpty && !trailing.IsEmpty && p.X > (leading.Left + trailing.Left) / 2) {
          caret++;
        }
      }
      if (line < 0) {
        return (caret, false);
      }
      // Within the line, never inside or after its line break.
      int start = editor.GetCharacterIndexFromLineIndex(line);
      int whole = start + editor.GetLineLength(line);
      int end = whole;
      while (end > start && (text[end - 1] == '\n' || text[end - 1] == '\r')) {
        end--;
      }
      caret = (int)Clamp(caret, start, end);
      // A row with no line break of its own wraps into the next.
      return (caret, caret == end && end == whole && end < text.Length);
    }

    private static double Clamp(double value, double min, double max) {
      return max < min ? min : Math.Max(min, Math.Min(max, value));
    }
  }
}
