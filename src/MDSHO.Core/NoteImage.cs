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
  }

  /// <summary>The NoteImages table. Images are shared by every note and history copy whose text names them.</summary>
  public interface INoteImageRepository {
    /// <summary>Keeps the PNG (once, by its hash) and returns its hash.</summary>
    string Add(byte[] png, int width, int height);
    /// <summary>The image, or null when it is not kept.</summary>
    NoteImage Get(string hash);
    bool Exists(string hash);
    /// <summary>Every image, by hash.</summary>
    List<NoteImage> GetAll();
    /// <summary>Every hash, in order.</summary>
    List<string> Hashes();
    void Delete(string hash);
  }
}
