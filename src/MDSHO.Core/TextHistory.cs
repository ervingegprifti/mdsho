using System;
using System.Globalization;
using System.Linq;

namespace MDSHO.Core {

  /// <summary>
  /// The text history of notes, snippets and comments (the History table): what a big removal is, how a copy is stamped
  /// and how the menu shows it. Nothing is time-based; the times are only labels.
  /// </summary>
  public static class TextHistory {
    /// <summary>A single edit that removes at least this many characters keeps a copy at once.</summary>
    public const int BigRemovalLength = 200;

    private const string StampFormat = "yyyy-MM-dd'T'HH:mm:ss";

    /// <summary>True when one edit removes half the text or more, or at least <see cref="BigRemovalLength"/> characters.</summary>
    public static bool IsBigRemoval(int removedLength, int lengthBefore) {
      return removedLength > 0 && (removedLength >= BigRemovalLength || removedLength * 2 >= lengthBefore);
    }

    /// <summary>Like <see cref="IsBigRemoval(int, int)"/> for one change from one text to another, an image counting as one character.</summary>
    public static bool IsBigRemoval(string before, string after, int removedLength) {
      int had = NoteImageText.Find(before).Count(), has = NoteImageText.Find(after).Count();
      int extra = NoteImageText.TokenLength - 1;
      return IsBigRemoval(removedLength - extra * Math.Max(0, had - has), (before ?? "").Length - extra * had);
    }

    /// <summary>A time as stored: local time to the second.</summary>
    public static string Stamp(DateTime time) {
      return time.ToString(StampFormat, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// "Today 14:05:09", "Yesterday 14:05:09", "19 Nov 14:05:09", or "19 Nov 2025 14:05:09" when it is not this year;
    /// empty for no or a bad time.
    /// </summary>
    public static string TimeLabel(string stamp, DateTime now) {
      if (!DateTime.TryParseExact(stamp, StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time)) {
        return "";
      }
      CultureInfo en = CultureInfo.InvariantCulture;
      if (time.Date == now.Date) {
        return "Today " + time.ToString("HH:mm:ss", en);
      }
      if (time.Date == now.Date.AddDays(-1)) {
        return "Yesterday " + time.ToString("HH:mm:ss", en);
      }
      return time.Year == now.Year ? time.ToString("d MMM HH:mm:ss", en) : time.ToString("d MMM yyyy HH:mm:ss", en);
    }

    /// <summary>A copy in the menu: only when it was kept, with "from PC" after it for a text another PC sent.</summary>
    public static string MenuLine(string keptAt, DateTime now, string fromPc) {
      string when = TimeLabel(keptAt, now);
      if (when.Length == 0) {
        when = "Unknown time";
      }
      return string.IsNullOrWhiteSpace(fromPc) ? when : when + "  ·  from " + fromPc.Trim();
    }

    /// <summary>
    /// Where an earlier text first differs from the current one, as a place in the earlier text (its end when it only
    /// stops sooner); -1 for the same text. Never inside a line end, an emoji or an image.
    /// </summary>
    public static int FirstDifference(string current, string earlier) {
      current ??= "";
      earlier ??= "";
      int at = current.AsSpan().CommonPrefixLength(earlier);
      if (at == current.Length && at == earlier.Length) {
        return -1;
      }
      if (at > 0 && at < earlier.Length
        && ((earlier[at - 1] == '\r' && earlier[at] == '\n') || (char.IsHighSurrogate(earlier[at - 1]) && char.IsLowSurrogate(earlier[at])))) {
        return at - 1;
      }
      int image = at == 0 ? -1 : earlier.LastIndexOf(NoteImageText.Marker, at - 1, Math.Min(at, NoteImageText.TokenLength - 1));
      return image >= 0 && NoteImageText.IsTokenAt(earlier, image) ? image : at;
    }
  }
}
