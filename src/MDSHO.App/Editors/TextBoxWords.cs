using MDSHO.Core;

namespace MDSHO.Editors {

  /// <summary>
  /// Where Ctrl+arrows, Ctrl+Backspace and Ctrl+Delete stop in a text box: runs of letters and digits, runs of other
  /// signs and every line end are words of their own, each with the spaces after it.
  /// </summary>
  public static class TextBoxWords {
    private enum Kind { Space, LineEnd, Letter, Sign }

    private static Kind KindOf(char c) {
      if (c == '\r' || c == '\n') {
        return Kind.LineEnd;
      }
      if (char.IsWhiteSpace(c)) {
        return Kind.Space;
      }
      System.Globalization.UnicodeCategory category = char.GetUnicodeCategory(c);
      bool mark = category == System.Globalization.UnicodeCategory.NonSpacingMark || category == System.Globalization.UnicodeCategory.SpacingCombiningMark;
      return char.IsLetterOrDigit(c) || char.IsSurrogate(c) || mark ? Kind.Letter : Kind.Sign;
    }

    /// <summary>The next stop after <paramref name="index"/>.</summary>
    public static int Next(string text, int index) {
      int i = index;
      if (i >= text.Length) {
        return text.Length;
      }
      Kind kind = KindOf(text[i]);
      if (NoteImageText.IsTokenAt(text, i)) {
        i += NoteImageText.TokenLength;
      } else if (kind == Kind.LineEnd) {
        i += text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
      } else {
        while (i < text.Length && KindOf(text[i]) == kind && !NoteImageText.IsTokenAt(text, i)) {
          i++;
        }
      }
      while (i < text.Length && KindOf(text[i]) == Kind.Space) {
        i++;
      }
      return i;
    }

    /// <summary>The stop before <paramref name="index"/>.</summary>
    public static int Previous(string text, int index) {
      int i = index;
      while (i > 0 && KindOf(text[i - 1]) == Kind.Space) {
        i--;
      }
      if (i == 0) {
        return 0;
      }
      if (EndsImage(text, i)) {
        return i - NoteImageText.TokenLength;
      }
      Kind kind = KindOf(text[i - 1]);
      if (kind == Kind.LineEnd) {
        return i - (i > 1 && text[i - 1] == '\n' && text[i - 2] == '\r' ? 2 : 1);
      }
      while (i > 0 && KindOf(text[i - 1]) == kind && !EndsImage(text, i)) {
        i--;
      }
      return i;
    }

    // An image is a word of its own.
    private static bool EndsImage(string text, int index) {
      return index >= NoteImageText.TokenLength && NoteImageText.IsTokenAt(text, index - NoteImageText.TokenLength);
    }
  }
}
