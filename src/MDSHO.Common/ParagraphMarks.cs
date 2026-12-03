using System;
using System.Collections.Generic;

namespace MDSHO.Common {

  /// <summary>
  /// Show paragraph marks in the Note window: which characters get a mark. A space shows ·, a tab
  /// →, and the end of a typed line (Enter: CRLF, or a lone LF or CR) ¶ in place of the line break. A line that Wrap
  /// text breaks ends with ↵ (the window finds those, since only it knows where the rows break). The marks are drawn
  /// over the text, never put in it.
  /// </summary>
  public static class ParagraphMarks {
    /// <summary>The mark of a space.</summary>
    public const string Space = "·";
    /// <summary>The mark of a tab.</summary>
    public const string Tab = "→";
    /// <summary>The mark of the end of a typed line, drawn where its line break starts.</summary>
    public const string LineEnd = "¶";
    /// <summary>The mark at the end of a row that Wrap text broke.</summary>
    public const string Wrap = "↵";

    /// <summary>
    /// The marks of the characters [<paramref name="first"/>, <paramref name="end"/>) of <paramref name="text"/>, in order.
    /// A CRLF gets one ¶, at its CR; nothing comes after the last line, since nothing ends it.
    /// </summary>
    public static List<(int Index, string Mark)> Find(string text, int first, int end) {
      List<(int Index, string Mark)> marks = new List<(int Index, string Mark)>();
      if (string.IsNullOrEmpty(text)) {
        return marks;
      }
      end = Math.Min(end, text.Length);
      for (int i = Math.Max(0, first); i < end; i++) {
        switch (text[i]) {
          case ' ':
            marks.Add((i, Space));
            break;
          case '\t':
            marks.Add((i, Tab));
            break;
          case '\r':
            marks.Add((i, LineEnd));
            break;
          case '\n':
            if (i == 0 || text[i - 1] != '\r') {
              marks.Add((i, LineEnd));
            }
            break;
        }
      }
      return marks;
    }
  }
}
