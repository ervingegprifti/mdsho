namespace MDSHO.Editors {

  /// <summary>
  /// Ctrl+D, as in Notepad++: with no selection the caret's line goes again below it and the caret stays where it was;
  /// a selection goes again right after itself and the copy is selected. A line runs up to its line end, however it
  /// wraps on screen. A block goes again right of itself. An image in a note is text too (its token), so it goes again with its line.
  /// </summary>
  public static class DuplicateText {

    /// <summary>Duplicates in the editor as one undo step.</summary>
    public static void Duplicate(INoteEditor editor) {
      if (editor.DuplicateBlock()) {
        return;
      }
      // A block without text is just a cursor here.
      editor.EndBlock();
      string text = editor.Text;
      int start = editor.SelectionStart, length = editor.SelectionLength;
      (int at, string copy) = What(text, start, length);
      editor.Select(at, 0);
      editor.SelectedText = copy;
      if (length > 0) {
        editor.Select(at, length);
      } else {
        editor.Select(start, 0);
      }
    }

    /// <summary>Where the copy goes and what it is.</summary>
    public static (int At, string Copy) What(string text, int start, int length) {
      if (length > 0) {
        return (start + length, text.Substring(start, length));
      }
      int lineStart = start;
      while (lineStart > 0 && text[lineStart - 1] != '\n' && text[lineStart - 1] != '\r') {
        lineStart--;
      }
      int lineEnd = start;
      while (lineEnd < text.Length && text[lineEnd] != '\n' && text[lineEnd] != '\r') {
        lineEnd++;
      }
      // The copy starts with the line's own line end; the last line has none, so it takes the text's first one.
      string lineBreak = LineBreakAt(text, lineEnd) ?? FirstLineBreak(text) ?? "\r\n";
      return (lineEnd, lineBreak + text.Substring(lineStart, lineEnd - lineStart));
    }

    private static string LineBreakAt(string text, int index) {
      if (index >= text.Length) {
        return null;
      }
      return text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n' ? "\r\n" : text[index].ToString();
    }

    private static string FirstLineBreak(string text) {
      int i = text.IndexOfAny(new[] { '\r', '\n' });
      return i < 0 ? null : LineBreakAt(text, i);
    }
  }
}
