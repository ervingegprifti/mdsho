using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace MDSHO.Core {

  /// <summary>
  /// The redacted words of a note (Shortcuts.NoteRedactions): words, not places, so every match is covered, also in
  /// longer words, in any case and when typed again. Stored as a JSON list, "" for none. The text itself stays as it is.
  /// Never put these words in the log, an error or a title.
  /// </summary>
  public static class NoteRedactions {
    /// <summary>Stands for one bar in a covered text (<see cref="Cover"/>): a character that no text uses.</summary>
    public const char Bar = '\uFDD0';

    /// <summary>What a screen reader says for a covered word.</summary>
    public const string Redacted = "redacted";

    /// <summary>
    /// An emptied list. "" means the note never had one, as after an update of MDSHO: sync then takes the list of another
    /// PC, while an emptied one empties the others too.
    /// </summary>
    public const string Emptied = "[]";

    /// <summary>The words, in the order they were added. Broken values and words that can't be redacted are skipped.</summary>
    public static IReadOnlyList<string> Parse(string stored) {
      List<string> words = new List<string>();
      if (string.IsNullOrWhiteSpace(stored)) {
        return words;
      }
      try {
        using (JsonDocument json = JsonDocument.Parse(stored)) {
          if (json.RootElement.ValueKind == JsonValueKind.Array) {
            foreach (JsonElement item in json.RootElement.EnumerateArray()) {
              if (item.ValueKind == JsonValueKind.String) {
                Add(words, item.GetString());
              }
            }
          }
        }
      } catch (Exception ex) when (ex is JsonException || ex is InvalidOperationException) {
        // Not a list of words: what could be read stays.
      }
      return words;
    }

    /// <summary>Adds the selected or typed text: one word (or phrase) per line, a known one only once.</summary>
    public static string With(string stored, string text) {
      List<string> words = Parse(stored).ToList();
      Add(words, text);
      return Format(words);
    }

    /// <summary>Takes a word out, in any case.</summary>
    public static string Without(string stored, string word) {
      List<string> words = Parse(stored).Where(w => !Same(w, word)).ToList();
      return words.Count > 0 ? Format(words) : string.IsNullOrEmpty(stored) ? "" : Emptied;
    }

    /// <summary>The words of both lists, the first one's first.</summary>
    public static string Merge(string first, string second) {
      List<string> words = Parse(first).ToList();
      foreach (string word in Parse(second)) {
        Add(words, word);
      }
      return words.Count == 0 && (first == Emptied || second == Emptied) ? Emptied : Format(words);
    }

    /// <summary>True when the text holds something to redact: a line with at least 2 characters that are not spaces.</summary>
    public static bool CanRedact(string text) => Lines(text).Any();

    /// <summary>
    /// What is covered: the start and length of each bar, in order. Matches that overlap share one bar. The id of an
    /// image is never touched.
    /// </summary>
    public static IReadOnlyList<(int Start, int Length)> Find(string text, IReadOnlyList<string> words) {
      List<(int Start, int Length)> bars = new List<(int Start, int Length)>();
      if (string.IsNullOrEmpty(text) || words == null || words.Count == 0) {
        return bars;
      }
      List<(int Start, int Length)> matches = words.SelectMany(w => Matches(text, w)).ToList();
      if (words.Count > 1) {
        matches.Sort();
      }
      foreach ((int start, int length) in matches) {
        (int Start, int Length) last = bars.Count > 0 ? bars[bars.Count - 1] : default;
        if (bars.Count > 0 && start < last.Start + last.Length) {
          bars[bars.Count - 1] = (last.Start, Math.Max(last.Start + last.Length, start + length) - last.Start);
        } else {
          bars.Add((start, length));
        }
      }
      return bars;
    }

    /// <summary>In how many places a word is covered.</summary>
    public static int Places(string text, string word) => Find(text, new[] { word }).Count;

    /// <summary>The word of the bar at a place: the longest one there when several share it. Null without a bar.</summary>
    public static string WordAt(string text, IReadOnlyList<string> words, int index) {
      foreach ((int start, int length) in Find(text, words)) {
        if (index >= start && index < start + length) {
          string covered = text.Substring(start, length);
          return words.Where(w => covered.Contains(w, StringComparison.OrdinalIgnoreCase)).MaxBy(w => w.Length);
        }
      }
      return null;
    }

    /// <summary>The text with one <see cref="Bar"/> in place of each covered part.</summary>
    public static string Cover(string text, IReadOnlyList<string> words) {
      IReadOnlyList<(int Start, int Length)> bars = Find(text, words);
      if (bars.Count == 0) {
        return text ?? "";
      }
      StringBuilder covered = new StringBuilder(text.Length);
      int from = 0;
      foreach ((int start, int length) in bars) {
        covered.Append(text, from, start - from).Append(Bar);
        from = start + length;
      }
      return covered.Append(text, from, text.Length - from).ToString();
    }

    /// <summary>A covered text in words, for screen readers.</summary>
    public static string Read(string covered) => (covered ?? "").Replace(Bar.ToString(), Redacted, StringComparison.Ordinal);

    // Every match of one word, also the ones that overlap each other.
    private static IEnumerable<(int Start, int Length)> Matches(string text, string word) {
      if (string.IsNullOrEmpty(word)) {
        yield break;
      }
      bool images = text.IndexOf(NoteImageText.Marker) >= 0;
      for (int at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0;
          at = at + 1 < text.Length ? text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase) : -1) {
        if (!images || !InImage(text, at, word.Length)) {
          yield return (at, word.Length);
        }
      }
    }

    private static bool InImage(string text, int start, int length) {
      int from = Math.Max(0, start - NoteImageText.TokenLength + 1);
      for (int at = text.IndexOf(NoteImageText.Marker, from, start + length - from); at >= 0 && at < start + length;
          at = text.IndexOf(NoteImageText.Marker, at + 1, start + length - at - 1)) {
        if (NoteImageText.IsTokenAt(text, at)) {
          return true;
        }
      }
      return false;
    }

    private static void Add(List<string> words, string text) {
      foreach (string line in Lines(text)) {
        if (!words.Any(w => Same(w, line))) {
          words.Add(line);
        }
      }
    }

    // The lines of a text that can be redacted, without the spaces around them; an image splits a line too.
    private static IEnumerable<string> Lines(string text) {
      if (string.IsNullOrEmpty(text)) {
        yield break;
      }
      if (text.IndexOf(NoteImageText.Marker) >= 0) {
        foreach (string hash in NoteImageText.Hashes(text)) {
          text = text.Replace(NoteImageText.Token(hash), "\n", StringComparison.Ordinal);
        }
      }
      foreach (string line in text.Split('\r', '\n')) {
        string word = line.Trim();
        if (word.Count(c => !char.IsWhiteSpace(c)) >= 2) {
          yield return word;
        }
      }
    }

    private static string Format(IEnumerable<string> words) {
      List<string> list = words.ToList();
      return list.Count == 0 ? "" : JsonSerializer.Serialize(list);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
  }
}
