using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MDSHO.Core {

  /// <summary>
  /// How an image sits in a note's text: <see cref="Marker"/> (U+FFFC) and then the SHA-256 of its PNG, one character
  /// from U+E000 to U+E0FF per byte. The id travels with the text, so cut, paste, undo, history and sync keep the right
  /// image. Anything else, a lone marker included, is plain text.
  /// </summary>
  public static class NoteImageText {
    /// <summary>The character an image starts with.</summary>
    public const char Marker = '￼';
    /// <summary>The bytes of a hash.</summary>
    public const int HashBytes = 32;
    /// <summary>The characters of one image: the marker and one per hash byte.</summary>
    public const int TokenLength = 1 + HashBytes;
    /// <summary>What an image shows as in a tooltip or a menu line.</summary>
    public const string ImageWord = "[image]";

    private const char ByteBase = '';

    /// <summary>The hash that names a PNG: its SHA-256 as 64 lowercase hex digits.</summary>
    public static string HashOf(byte[] png) {
      return Convert.ToHexStringLower(SHA256.HashData(png ?? Array.Empty<byte>()));
    }

    /// <summary>True for 64 hex digits.</summary>
    public static bool IsHash(string hash) {
      return hash != null && hash.Length == HashBytes * 2 && hash.All(Uri.IsHexDigit);
    }

    /// <summary>The text of the image with this hash. Throws for a bad hash.</summary>
    public static string Token(string hash) {
      if (!IsHash(hash)) {
        throw new ArgumentException("Not a SHA-256 hash.", nameof(hash));
      }
      byte[] bytes = Convert.FromHexString(hash);
      StringBuilder sb = new StringBuilder(TokenLength).Append(Marker);
      foreach (byte b in bytes) {
        sb.Append((char)(ByteBase + b));
      }
      return sb.ToString();
    }

    /// <summary>True when an image starts at this place.</summary>
    public static bool IsTokenAt(string text, int index) {
      if (text == null || index < 0 || index + TokenLength > text.Length || text[index] != Marker) {
        return false;
      }
      for (int i = index + 1; i < index + TokenLength; i++) {
        if (text[i] < ByteBase || text[i] > ByteBase + 0xFF) {
          return false;
        }
      }
      return true;
    }

    /// <summary>The hash of the image at this place, or null when none starts there.</summary>
    public static string HashAt(string text, int index) {
      if (!IsTokenAt(text, index)) {
        return null;
      }
      byte[] bytes = new byte[HashBytes];
      for (int i = 0; i < HashBytes; i++) {
        bytes[i] = (byte)(text[index + 1 + i] - ByteBase);
      }
      return Convert.ToHexStringLower(bytes);
    }

    /// <summary>Every image in the text, in order, with where it starts.</summary>
    public static IEnumerable<(int Index, string Hash)> Find(string text) {
      if (text == null) {
        yield break;
      }
      int at = text.IndexOf(Marker);
      while (at >= 0) {
        string hash = HashAt(text, at);
        if (hash != null) {
          yield return (at, hash);
          at += TokenLength;
        } else {
          at++;
        }
        at = at < text.Length ? text.IndexOf(Marker, at) : -1;
      }
    }

    /// <summary>The hashes of the images in the text, each once, in order.</summary>
    public static IReadOnlyList<string> Hashes(string text) {
      return Find(text).Select(f => f.Hash).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>True when the text holds an image.</summary>
    public static bool HasImage(string text) {
      return Find(text).Any();
    }

    /// <summary>The text without its images: plain text for other apps.</summary>
    public static string Strip(string text) {
      return Replace(text, "");
    }

    /// <summary>The text with each image as <see cref="ImageWord"/>.</summary>
    public static string AsWords(string text) {
      return Replace(text, ImageWord);
    }

    /// <summary>Text from another app: images and lone markers taken out.</summary>
    public static string Clean(string text) {
      return Strip(text).Replace(Marker.ToString(), "", StringComparison.Ordinal);
    }

    private static string Replace(string text, string with) {
      if (string.IsNullOrEmpty(text)) {
        return "";
      }
      if (text.IndexOf(Marker) < 0) {
        return text;
      }
      StringBuilder sb = new StringBuilder(text.Length);
      int from = 0;
      foreach ((int index, string _) in Find(text)) {
        sb.Append(text, from, index - from).Append(with);
        from = index + TokenLength;
      }
      return sb.Append(text, from, text.Length - from).ToString();
    }
  }
}
