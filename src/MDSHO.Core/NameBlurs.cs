using System.Globalization;
using System.Text;

namespace MDSHO.Core {

  /// <summary>
  /// Whether a name is blurred on this PC. A panel, a group and a button each keep a value of their own; what shows is the
  /// nearest value that is set, going up from the button through its groups to its panel.
  /// </summary>
  public static class NameBlurs {
    /// <summary>No value of its own: it follows what it is in.</summary>
    public const long NotSet = 0;
    /// <summary>Blurred by itself.</summary>
    public const long Blurred = 1;
    /// <summary>Shown, though what it is in is blurred.</summary>
    public const long Shown = 2;

    /// <summary>The longest stand-in; the rest of a longer name is out of view anyway.</summary>
    public const int LongestStandIn = 200;

    // The letters a stand-in is made of. The view has the shapes for exactly these.
    private const string Capitals = "RNSTAE", Small = "neaskt", Digits = "3564";

    /// <summary>
    /// The made-up letters that stand for a blurred name: as many as it has, with a capital for a capital, a digit for a
    /// digit and a space for a space. Which letter comes from the row's ID and the place in the name, never from the letter
    /// that is there, so it tells only how the name is built.
    /// </summary>
    public static string StandIn(string name, long id) {
      StringBuilder text = new StringBuilder();
      foreach (Rune letter in (name ?? "").EnumerateRunes()) {
        UnicodeCategory kind = Rune.GetUnicodeCategory(letter);
        if (kind is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format) {
          // Takes no room of its own.
          continue;
        }
        string from = Rune.IsWhiteSpace(letter) || Rune.IsControl(letter) ? " "
          : kind is UnicodeCategory.UppercaseLetter or UnicodeCategory.TitlecaseLetter ? Capitals
          : Rune.IsLetter(letter) ? Small
          : Rune.IsDigit(letter) ? Digits : "-";
        // Chinese, Japanese and Korean letters and emoji are about twice as wide.
        for (int i = IsWide(letter.Value) ? 2 : 1; i > 0 && text.Length < LongestStandIn; i--) {
          text.Append(from[Pick(id, text.Length, from.Length)]);
        }
        if (text.Length >= LongestStandIn) {
          break;
        }
      }
      return text.ToString();
    }

    private static bool IsWide(int letter) => letter is >= 0x1100 and <= 0x115F or >= 0x2E80 and <= 0xD7A3 or >= 0xF900 and <= 0xFAFF
      or >= 0xFF00 and <= 0xFF60 or >= 0x1F300;

    // Any number below count, always the same one for a row and a place.
    private static int Pick(long id, int at, int count) {
      ulong mixed = unchecked((ulong)id * 0x9E3779B97F4A7C15UL + (ulong)(at + 1) * 0xBF58476D1CE4E5B9UL);
      mixed = unchecked((mixed ^ (mixed >> 30)) * 0x94D049BB133111EBUL);
      return (int)((mixed ^ (mixed >> 31)) % (ulong)count);
    }

    /// <summary>True when the name is blurred, from its own value and whether what it is in is blurred.</summary>
    public static bool IsBlurred(long own, bool isParentBlurred) => own == Blurred || (own != Shown && isParentBlurred);

    /// <summary>
    /// The own value of an item that was moved or copied to another place: a name that was blurred never shows because of
    /// it, and one that was shown follows the new place.
    /// </summary>
    public static long AfterMove(long own, bool wasBlurred, bool isParentBlurred) =>
      own == Blurred || (wasBlurred && !isParentBlurred) ? Blurred : NotSet;
  }
}
