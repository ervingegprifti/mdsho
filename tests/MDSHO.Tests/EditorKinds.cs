using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The kinds of text window the editor behaviour tests run in, as <see cref="LiveHighlightTests.Open"/> takes them.
  /// Today every window edits with a text box. Another editor of a note is added to <see cref="Note"/> (and to Open),
  /// and every behaviour test then runs with it too.
  /// </summary>
  public static class EditorKinds {

    public static TheoryData<string> Note => new TheoryData<string> { "note" };

    public static TheoryData<string> Every {
      get {
        TheoryData<string> kinds = Note;
        kinds.Add("comment");
        kinds.Add("snippet");
        return kinds;
      }
    }
  }
}
