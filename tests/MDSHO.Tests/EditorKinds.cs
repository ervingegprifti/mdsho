using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The kinds of text window the editor behaviour tests run in, as <see cref="LiveHighlightTests.Open"/> takes them.
  /// A note edits with AvalonEdit, a comment and a snippet with a text box, so <see cref="Every"/> runs a behaviour in
  /// both editors.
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
