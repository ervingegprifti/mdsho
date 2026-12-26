using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Data;

namespace MDSHO.Editors {

  /// <summary>
  /// Shows each image token in a note's text as its picture, one element for all its characters, so the caret, the
  /// selection, Delete and Backspace treat it as one character. One image pixel is one screen pixel; a picture wider
  /// than the text is made smaller to fit, never bigger.
  /// </summary>
  internal sealed class NoteImageGenerator : VisualLineElementGenerator {
    /// <summary>The size of the box shown for an image whose bytes are not here.</summary>
    public const double MissingWidth = 120, MissingHeight = 80;
    // Room kept right of a picture for the caret.
    private const double CaretRoom = 2;

    private readonly TextView view;
    private readonly Dictionary<string, BitmapSource> pictures = new Dictionary<string, BitmapSource>(StringComparer.Ordinal);

    public NoteImageGenerator(TextView view) {
      this.view = view;
      this.Room = () => view.ActualWidth;
    }

    /// <summary>The width a picture fits, before the room for the caret.</summary>
    public Func<double> Room { get; set; }

    /// <summary>Where the images come from.</summary>
    public Func<string, NoteImage> Lookup { get; set; } = hash => DataStore.NoteImages.Get(hash);

    /// <summary>Forgets the pictures not found, so they are looked up again at the next draw.</summary>
    public void ForgetMissing() {
      List<string> missing = new List<string>();
      foreach (KeyValuePair<string, BitmapSource> p in this.pictures) {
        if (p.Value == null) {
          missing.Add(p.Key);
        }
      }
      missing.ForEach(h => this.pictures.Remove(h));
    }

    // The next image of the line being laid out, once looked for (-1 for none): asked again after every other element.
    private int? next;

    public override void StartGeneration(ITextRunConstructionContext context) {
      base.StartGeneration(context);
      this.next = null;
    }

    public override int GetFirstInterestedOffset(int startOffset) {
      if (this.next == null || (this.next >= 0 && this.next < startOffset)) {
        this.next = FirstImage(startOffset);
      }
      return this.next.Value;
    }

    private int FirstImage(int startOffset) {
      TextDocument document = CurrentContext.Document;
      int end = CurrentContext.VisualLine.LastDocumentLine.EndOffset;
      for (int at = startOffset; at < end;) {
        int found = document.IndexOf(NoteImageText.Marker, at, end - at);
        if (found < 0) {
          return -1;
        }
        if (HashAt(document, found) != null) {
          return found;
        }
        at = found + 1;
      }
      return -1;
    }

    public override VisualLineElement ConstructElement(int offset) {
      string hash = HashAt(CurrentContext.Document, offset);
      if (hash == null) {
        return null;
      }
      FrameworkElement shown = Element(hash);
      // The selection shade is laid over the picture, which would hide one drawn under it.
      Grid frame = new Grid { Tag = Frame, Width = shown.Width, Height = shown.Height };
      frame.Children.Add(shown);
      frame.Children.Add(new System.Windows.Shapes.Rectangle { Fill = Brushes.Transparent, IsHitTestVisible = false });
      return new InlineObjectElement(NoteImageText.TokenLength, frame);
    }

    private const string Frame = "NoteImageFrame";

    /// <summary>Lays a shade over an image's element, or takes it off (null).</summary>
    public static void Shade(UIElement element, Brush shade) {
      if (element is Grid grid && Frame.Equals(grid.Tag) && grid.Children.Count == 2 && grid.Children[1] is System.Windows.Shapes.Rectangle cover) {
        Brush fill = shade ?? Brushes.Transparent;
        if (!ReferenceEquals(cover.Fill, fill)) {
          cover.Fill = fill;
        }
      }
    }

    private static string HashAt(TextDocument document, int offset) {
      if (offset + NoteImageText.TokenLength > document.TextLength) {
        return null;
      }
      return NoteImageText.HashAt(document.GetText(offset, NoteImageText.TokenLength), 0);
    }

    private FrameworkElement Element(string hash) {
      BitmapSource picture = Picture(hash);
      if (picture == null) {
        return Missing();
      }
      double dpi = VisualTreeHelper.GetDpi(this.view).DpiScaleX;
      double width = picture.PixelWidth / dpi, height = picture.PixelHeight / dpi;
      double room = this.Room() - CaretRoom;
      if (room > 0 && width > room) {
        height *= room / width;
        width = room;
      }
      Image image = new Image { Source = picture, Width = width, Height = height, Stretch = Stretch.Fill, Tag = hash };
      RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
      return image;
    }

    private BitmapSource Picture(string hash) {
      if (this.pictures.TryGetValue(hash, out BitmapSource known)) {
        return known;
      }
      BitmapSource picture = null;
      try {
        NoteImage row = this.Lookup(hash);
        if (row?.Png != null) {
          picture = NoteImagePictures.Decode(row.Png);
        }
      } catch (Exception ex) {
        AppLog.Warning(ex, "A note image could not be shown");
      }
      this.pictures[hash] = picture;
      return picture;
    }

    private static FrameworkElement Missing() {
      return new Border {
        Tag = "MissingImage",
        Width = MissingWidth,
        Height = MissingHeight,
        Background = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0x80, 0x80, 0x80)),
        BorderThickness = new Thickness(1),
        Child = new TextBlock {
          Text = "Image missing",
          FontSize = 11,
          HorizontalAlignment = HorizontalAlignment.Center,
          VerticalAlignment = VerticalAlignment.Center,
          Foreground = new SolidColorBrush(Color.FromArgb(0xC0, 0x80, 0x80, 0x80))
        }
      };
    }
  }
}
