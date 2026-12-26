using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using MDSHO.Core;

namespace MDSHO.Editors {

  /// <summary>
  /// What a note puts on the clipboard. Other apps get the text without its images, and a picture when the selection is
  /// one image. MDSHO also gets <see cref="Format"/>: the text with its image tokens and the bytes of each image, so a
  /// paste in any note shows them, even after the image was cleaned away.
  /// </summary>
  public static class NoteClipboard {
    /// <summary>The clipboard format of a note's text with its images.</summary>
    public const string Format = "MDSHO.NoteText";

    /// <summary>Visual Studio's mark for a copied block, which Notepad++ uses too.</summary>
    public const string VisualStudioBlock = "MSDEVColumnSelect";

    /// <summary>Notepad++'s other mark for a copied block, from Borland's editors: one byte, <see cref="BorlandColumn"/>.</summary>
    public const string BorlandBlock = "Borland IDE Block Type";

    /// <summary>The byte that says the text is a block.</summary>
    public const byte BorlandColumn = 2;

    /// <summary>MDSHO's own mark for a copied block: its text then has one line for each row, and nothing after the last.</summary>
    public const string BlockFormat = "MDSHO.NoteBlock";

    /// <summary>Marks a copied text as a block, for MDSHO, Visual Studio and Notepad++; its rows are the lines of the text.</summary>
    public static void MarkAsBlock(DataObject data) {
      data.SetData(BlockFormat, "1");
      // Only that it is there counts.
      data.SetData(VisualStudioBlock, new MemoryStream(new byte[] { 0 }));
      data.SetData(BorlandBlock, new MemoryStream(new[] { BorlandColumn }));
    }

    /// <summary>True when the text on the clipboard was copied as a block, in a note, Visual Studio, Notepad++ or a like editor.</summary>
    public static bool IsBlock(IDataObject data) {
      try {
        return data != null && (data.GetDataPresent(BlockFormat) || data.GetDataPresent(VisualStudioBlock)
          || (data.GetDataPresent(BorlandBlock) && data.GetData(BorlandBlock) is MemoryStream kind && kind.ReadByte() == BorlandColumn));
      } catch (System.Runtime.InteropServices.ExternalException) {
        return false;
      }
    }

    /// <summary>The rows of a copied block. Other editors end the last one with a line end too.</summary>
    public static IReadOnlyList<string> RowsOf(IDataObject data, string text) {
      List<string> rows = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None).ToList();
      if (rows.Count > 1 && rows[rows.Count - 1].Length == 0 && !data.GetDataPresent(BlockFormat)) {
        rows.RemoveAt(rows.Count - 1);
      }
      return rows;
    }

    /// <summary>The data for a selection, or null for one without images (plain text is enough then).</summary>
    public static DataObject Make(string selected, Func<string, NoteImage> lookup) {
      DataObject data = new DataObject();
      return Fill(data, selected, lookup) ? data : null;
    }

    /// <summary>
    /// Puts a selection with images in the data, over any text already there (a drag's); false, leaving the data as it
    /// is, for a selection without images.
    /// </summary>
    public static bool Fill(DataObject data, string selected, Func<string, NoteImage> lookup) {
      List<string> hashes = NoteImageText.Find(selected).Select(f => f.Hash).Distinct(StringComparer.Ordinal).ToList();
      if (hashes.Count == 0) {
        return false;
      }
      JsonArray images = new JsonArray();
      foreach (string hash in hashes) {
        NoteImage image = lookup(hash);
        if (image?.Png != null) {
          images.Add(new JsonObject { ["hash"] = hash, ["width"] = image.Width, ["height"] = image.Height, ["png"] = Convert.ToBase64String(image.Png) });
        }
      }
      data.SetData(Format, new JsonObject { ["text"] = selected, ["images"] = images }.ToJsonString());
      bool oneImage = selected.Length == NoteImageText.TokenLength;
      if (oneImage) {
        NoteImage image = lookup(hashes[0]);
        if (image?.Png != null) {
          data.SetData(DataFormats.Bitmap, NoteImagePictures.Decode(image.Png));
          data.SetData("PNG", new MemoryStream(image.Png));
        }
      }
      // Text another app takes has no tokens.
      string plain = NoteImageText.Strip(selected);
      foreach (string format in new[] { DataFormats.UnicodeText, DataFormats.Text, typeof(string).FullName }) {
        if (!oneImage || data.GetDataPresent(format, false)) {
          data.SetData(format, plain, false);
        }
      }
      return true;
    }

    /// <summary>
    /// The text of a note's copy on the clipboard, after keeping (with <paramref name="keep"/>) each image whose bytes
    /// match its hash; null when there is none or it can't be read.
    /// </summary>
    public static string Read(IDataObject data, Action<byte[], int, int> keep) {
      string json;
      try {
        json = data != null && data.GetDataPresent(Format) ? data.GetData(Format) as string : null;
      } catch (System.Runtime.InteropServices.ExternalException) {
        return null;
      }
      if (json == null) {
        return null;
      }
      try {
        JsonObject payload = JsonNode.Parse(json) as JsonObject;
        string text = (string)payload?["text"];
        if (text == null) {
          return null;
        }
        foreach (JsonObject image in (payload["images"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()) {
          byte[] png = Convert.FromBase64String((string)image["png"] ?? "");
          if (NoteImageText.HashOf(png) == (string)image["hash"]) {
            keep(png, (int?)image["width"] ?? 0, (int?)image["height"] ?? 0);
          }
        }
        return text;
      } catch (Exception ex) when (ex is JsonException || ex is FormatException || ex is InvalidOperationException) {
        return null;
      }
    }
  }
}
