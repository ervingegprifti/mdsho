namespace MDSHO.Core {

  /// <summary>
  /// The More options settings of one note, comment or snippet window, saved with its button: Highlight current line,
  /// Highlight whole words only, Highlight matching case only, Wrap text and Show paragraph marks. A note keeps its wrap
  /// with its window place, so its WrapText here is not used. Only a note's window has paragraph marks, so ShowMarks is
  /// kept only for a note's text (Shortcuts.NoteShowMarks); a snippet's and a comment's are never shown or saved.
  /// </summary>
  public sealed record TextViewOptions(bool CurrentLine = true, bool WholeWords = false, bool MatchCase = false, bool WrapText = false, bool ShowMarks = false) {
    /// <summary>A new item: current line on, the rest off (paragraph marks too).</summary>
    public static readonly TextViewOptions Default = new TextViewOptions();
  }
}
