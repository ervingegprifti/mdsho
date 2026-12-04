using System;
using System.Collections.Generic;

namespace MDSHO.Core {

  /// <summary>One image pasted in a note: its PNG and size, named by the hash its token in the text holds.</summary>
  public sealed class NoteImage {
    /// <summary>The SHA-256 of <see cref="Png"/> as 64 lowercase hex digits.</summary>
    public string Hash { get; set; }
    public byte[] Png { get; set; }
    /// <summary>The width in pixels.</summary>
    public int Width { get; set; }
    /// <summary>The height in pixels.</summary>
    public int Height { get; set; }
    /// <summary>When it was first kept: UTC milliseconds since 1970.</summary>
    public long AddedAt { get; set; }

    /// <summary>The width and height a PNG's header gives, or 0 and 0 for bytes that are not a PNG.</summary>
    public static (int Width, int Height) SizeOf(byte[] png) {
      byte[] start = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 };
      if (png == null || png.Length < 24 || !png.AsSpan(0, start.Length).SequenceEqual(start)) {
        return (0, 0);
      }
      int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
      int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
      return width > 0 && height > 0 ? (width, height) : (0, 0);
    }
  }

  /// <summary>How big pasted images may be. Every image goes into each backup, export and sync upload.</summary>
  public static class NoteImageLimits {
    /// <summary>The longest side in pixels; a bigger picture is made smaller (a 4K screenshot still fits).</summary>
    public const int MaxSide = 4096;
    /// <summary>The most bytes of PNG one image may take.</summary>
    public const long MaxImageBytes = 10L * 1024 * 1024;
    /// <summary>The most bytes of PNG the images of one note may take together.</summary>
    public const long MaxNoteBytes = 50L * 1024 * 1024;
  }

  /// <summary>The NoteImages table. Images are shared by every note and history copy whose text names them.</summary>
  public interface INoteImageRepository {
    /// <summary>Keeps the PNG (once, by its hash) and returns its hash. An <paramref name="addedAt"/> of 0 is now.</summary>
    string Add(byte[] png, int width, int height, long addedAt = 0);
    /// <summary>The image, or null when it is not kept.</summary>
    NoteImage Get(string hash);
    bool Exists(string hash);
    /// <summary>Every image, by hash.</summary>
    List<NoteImage> GetAll();
    /// <summary>Every image without its bytes, by hash.</summary>
    List<NoteImage> GetInfo();
    /// <summary>Deletes each image that no note's text and no text history shows; returns how many.</summary>
    int DeleteUnused();
    /// <summary>Every hash, in order.</summary>
    List<string> Hashes();
    void Delete(string hash);
    /// <summary>The bytes of PNG the kept images among these hashes take together.</summary>
    long Bytes(IEnumerable<string> hashes);
  }
}
