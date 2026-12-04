using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MDSHO.Core;

namespace MDSHO.Editors {

  /// <summary>A picture made ready to keep in a note: PNG, at most <see cref="NoteImageLimits.MaxSide"/> on its longest side.</summary>
  public sealed record NotePicture(byte[] Png, int Width, int Height);

  /// <summary>Turns pasted pictures into PNG for a note, and PNG back into pictures to show.</summary>
  public static class NoteImagePictures {
    private static readonly byte[] PngStart = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>A frozen picture of PNG (or other image) bytes.</summary>
    public static BitmapSource Decode(byte[] bytes) {
      BitmapImage image = new BitmapImage();
      using (MemoryStream stream = new MemoryStream(bytes)) {
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
      }
      image.Freeze();
      return image;
    }

    /// <summary>The bytes of an image file or of PNG on the clipboard. A PNG that needs no change is kept as it is.</summary>
    public static NotePicture FromBytes(byte[] bytes) {
      BitmapSource source;
      using (MemoryStream stream = new MemoryStream(bytes)) {
        BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        source = decoder.Frames[0];
      }
      bool png = bytes.Length >= PngStart.Length && bytes.Take(PngStart.Length).SequenceEqual(PngStart);
      if (png && Math.Max(source.PixelWidth, source.PixelHeight) <= NoteImageLimits.MaxSide) {
        return new NotePicture(bytes, source.PixelWidth, source.PixelHeight);
      }
      return FromBitmap(source);
    }

    /// <summary>A picture as PNG, made smaller when its longest side is over the limit.</summary>
    public static NotePicture FromBitmap(BitmapSource source) {
      int longest = Math.Max(source.PixelWidth, source.PixelHeight);
      if (longest > NoteImageLimits.MaxSide) {
        double scale = (double)NoteImageLimits.MaxSide / longest;
        int width = Math.Max(1, (int)Math.Round(source.PixelWidth * scale));
        int height = Math.Max(1, (int)Math.Round(source.PixelHeight * scale));
        TransformedBitmap smaller = new TransformedBitmap(source, new ScaleTransform((double)width / source.PixelWidth, (double)height / source.PixelHeight));
        source = smaller;
      }
      PngBitmapEncoder encoder = new PngBitmapEncoder();
      encoder.Frames.Add(BitmapFrame.Create(source));
      using (MemoryStream stream = new MemoryStream()) {
        encoder.Save(stream);
        return new NotePicture(stream.ToArray(), source.PixelWidth, source.PixelHeight);
      }
    }
  }
}
