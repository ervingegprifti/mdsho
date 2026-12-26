using System;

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

    /// <summary>How many different blurred shapes there are.</summary>
    public const int ShapeCount = 6;

    /// <summary>The shape that stands for a blurred name: by the row's ID, never by the name.</summary>
    public static int ShapeOf(long id) => (int)(Math.Abs(id) % ShapeCount);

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
