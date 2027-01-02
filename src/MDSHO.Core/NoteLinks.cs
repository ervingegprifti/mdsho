using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MDSHO.Core {

  /// <summary>
  /// The web addresses in the text of a note: http://, https:// and www. ones. They are found in the text, nothing is stored.
  /// </summary>
  public static class NoteLinks {
    private const string Www = "www.";
    private const string Opening = "([{", Closing = ")]}";

    // Not inside a word, a path or an email address. It ends at a space, a quote, a < or >, or a picture in the note.
    private static readonly Regex Address = new Regex(@"(?<![\w.@/\\-])(?:https?://|www\.)[^\s<>""\u201C\u201D\u00AB\u00BB\uE000-\uF8FF\uFDD0\uFFFC]+",
      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The places of the addresses in a text, in order.</summary>
    public static IReadOnlyList<(int Start, int Length)> Find(string text) {
      List<(int Start, int Length)> found = new List<(int, int)>();
      if (string.IsNullOrEmpty(text)) {
        return found;
      }
      foreach (Match match in Address.Matches(text)) {
        string link = WithoutEndSigns(match.Value);
        if (IsAddress(link)) {
          found.Add((match.Index, link.Length));
        }
      }
      return found;
    }

    /// <summary>The address to open for a link as it is written: one that starts with www. gets https://.</summary>
    public static string AddressOf(string link) => IsWww(link) ? "https://" + link : link;

    private static bool IsWww(string link) => link.StartsWith(Www, StringComparison.OrdinalIgnoreCase);

    // The signs of the sentence around it: a full stop, a comma, a bracket that was opened before the address.
    private static string WithoutEndSigns(string link) {
      int[] open = Opening.Select(sign => link.Count(c => c == sign)).ToArray();
      int[] closed = Closing.Select(sign => link.Count(c => c == sign)).ToArray();
      int end = link.Length;
      while (end > 0) {
        char last = link[end - 1];
        int bracket = Closing.IndexOf(last);
        if (bracket >= 0 && closed[bracket] > open[bracket]) {
          closed[bracket]--;
        } else if (".,;:!?'*\u2019\u2026".IndexOf(last) < 0) {
          break;
        }
        end--;
      }
      return link.Substring(0, end);
    }

    private static bool IsAddress(string link) {
      if (!Uri.TryCreate(AddressOf(link), UriKind.Absolute, out Uri uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) {
        return false;
      }
      string[] parts = uri.Host.Split('.');
      return parts.All(p => p.Length > 0) && (!IsWww(link) || parts.Length > 2);
    }
  }
}
