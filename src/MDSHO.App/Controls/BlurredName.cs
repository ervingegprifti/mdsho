using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MDSHO.Core;

namespace MDSHO.Controls {

  /// <summary>
  /// What stands in the place of a blurred name: made-up letters, blurred, in the colour of the text. It never gets the
  /// real name, and it always has the same length, so it tells nothing about it. There are a few shapes; the row picks one.
  /// Each shape is blurred once to a small picture that every name shares (no blur effect, which a panel, a transparent
  /// window, would draw again and again).
  /// </summary>
  public sealed class BlurredName : Control {
    // Two words on top of each other: one blurred word alone can still be read.
    private static readonly (string, string)[] Words = {
      ("morun leska", "tasel ombir"), ("bi rolaneso", "ka venurilm"), ("venak sulom", "zorim naket"),
      ("nesora ulam", "kamilu sobe"), ("kamo sirenu", "velu nosrak"), ("tarin mekso", "solem dakur")
    };
    // At 12 px text; other sizes in proportion.
    private const double WidthAt12 = 84;
    private const double SigmaAt12 = 3;
    private const int MaxPictures = 256;

    private readonly record struct MaskKey(int Shape, double FontSize, double Scale);
    private sealed record Mask(int Width, int Height, byte[] Alpha);
    private static readonly Dictionary<MaskKey, Mask> Masks = new Dictionary<MaskKey, Mask>();
    private static readonly Dictionary<(MaskKey, Color), BitmapSource> Pictures = new Dictionary<(MaskKey, Color), BitmapSource>();

    /// <summary>How many different shapes there are.</summary>
    public static int ShapeCount => NameBlurs.ShapeCount;
    /// <summary>How many pictures are kept.</summary>
    public static int PictureCount => Pictures.Count;

    /// <summary>Dependency property of Shape.</summary>
    public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register(nameof(Shape), typeof(int), typeof(BlurredName),
      new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Which shape it draws (0 to <see cref="ShapeCount"/> - 1; nothing below 0).</summary>
    public int Shape { get { return (int)GetValue(ShapeProperty); } set { SetValue(ShapeProperty, value); } }

    static BlurredName() {
      FocusableProperty.OverrideMetadata(typeof(BlurredName), new FrameworkPropertyMetadata(false));
    }

    /// <inheritdoc/>
    // A little less than a line of text, so a row keeps its height.
    protected override Size MeasureOverride(Size constraint) => new Size(WidthAt12 * this.FontSize / 12, this.FontSize * 1.3);

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext dc) {
      if (this.Shape < 0 || this.Foreground is not SolidColorBrush brush) {
        return;
      }
      BitmapSource picture = Picture(this.Shape, brush.Color, this.FontSize, VisualTreeHelper.GetDpi(this).DpiScaleX);
      double pad = Pad(this.FontSize);
      dc.DrawImage(picture, new Rect(-pad, -pad, picture.Width, picture.Height));
    }

    /// <inheritdoc/>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) {
      base.OnDpiChanged(oldDpi, newDpi);
      // The picture for the new scale.
      InvalidateVisual();
    }

    // Room around the words for the blur to fade out.
    private static double Pad(double fontSize) => Math.Ceiling(SigmaAt12 * 3 * fontSize / 12);

    /// <summary>The blurred shape in a colour, for a text size and a screen scale (1 = 100%); made once and shared.</summary>
    public static BitmapSource Picture(int shape, Color color, double fontSize, double scale) {
      MaskKey key = new MaskKey(shape % ShapeCount, fontSize, scale);
      if (Pictures.TryGetValue((key, color), out BitmapSource picture)) {
        return picture;
      }
      if (Pictures.Count >= MaxPictures) {
        // Dragging in the colour picker makes many colours; the ones in use are quickly made again.
        Pictures.Clear();
      }
      if (!Masks.TryGetValue(key, out Mask mask)) {
        if (Masks.Count >= MaxPictures) {
          Masks.Clear();
        }
        Masks[key] = mask = MakeMask(key);
      }
      byte[] pixels = new byte[mask.Alpha.Length * 4];
      for (int i = 0; i < mask.Alpha.Length; i++) {
        int alpha = mask.Alpha[i] * color.A / 255;
        pixels[i * 4] = (byte)(color.B * alpha / 255);
        pixels[i * 4 + 1] = (byte)(color.G * alpha / 255);
        pixels[i * 4 + 2] = (byte)(color.R * alpha / 255);
        pixels[i * 4 + 3] = (byte)alpha;
      }
      picture = BitmapSource.Create(mask.Width, mask.Height, 96 * scale, 96 * scale, PixelFormats.Pbgra32, null, pixels, mask.Width * 4);
      picture.Freeze();
      Pictures[(key, color)] = picture;
      return picture;
    }

    private static Mask MakeMask(MaskKey key) {
      double pad = Pad(key.FontSize), width = WidthAt12 * key.FontSize / 12, height = key.FontSize + 4;
      DrawingVisual visual = new DrawingVisual();
      using (DrawingContext dc = visual.RenderOpen()) {
        foreach (string word in new[] { Words[key.Shape].Item1, Words[key.Shape].Item2 }) {
          FormattedText text = new FormattedText(word, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), key.FontSize, Brushes.Black, key.Scale);
          // Every word stretched to the same length, on the same line.
          dc.PushTransform(new TranslateTransform(pad, pad + key.FontSize - text.Baseline));
          dc.PushTransform(new ScaleTransform(width / text.WidthIncludingTrailingWhitespace, 1));
          dc.DrawText(text, new Point(0, 0));
          dc.Pop();
          dc.Pop();
        }
      }
      int w = (int)Math.Ceiling((width + 2 * pad) * key.Scale), h = (int)Math.Ceiling((height + 2 * pad) * key.Scale);
      RenderTargetBitmap sharp = new RenderTargetBitmap(w, h, 96 * key.Scale, 96 * key.Scale, PixelFormats.Pbgra32);
      sharp.Render(visual);
      byte[] pixels = new byte[w * h * 4];
      sharp.CopyPixels(pixels, w * 4, 0);
      double[] alpha = new double[w * h];
      for (int i = 0; i < alpha.Length; i++) {
        alpha[i] = pixels[i * 4 + 3];
      }
      double[] weights = Weights(SigmaAt12 * key.FontSize / 12 * key.Scale);
      alpha = Blur(Blur(alpha, w, h, 1, weights), h, w, w, weights);
      byte[] result = new byte[alpha.Length];
      for (int i = 0; i < result.Length; i++) {
        result[i] = (byte)Math.Round(alpha[i]);
      }
      return new Mask(w, h, result);
    }

    // A Gaussian curve out to three times its width; the weights add up to 1.
    private static double[] Weights(double sigma) {
      int radius = (int)Math.Ceiling(sigma * 3);
      double[] weights = new double[radius * 2 + 1];
      double sum = 0;
      for (int i = 0; i < weights.Length; i++) {
        double x = i - radius;
        sum += weights[i] = Math.Exp(-x * x / (2 * sigma * sigma));
      }
      for (int i = 0; i < weights.Length; i++) {
        weights[i] /= sum;
      }
      return weights;
    }

    // Blurs along lines of `length` values that are `step` apart (1: rows, else columns).
    private static double[] Blur(double[] from, int length, int lines, int step, double[] weights) {
      double[] to = new double[from.Length];
      int radius = weights.Length / 2;
      for (int line = 0; line < lines; line++) {
        int start = step == 1 ? line * length : line;
        for (int at = 0; at < length; at++) {
          double sum = 0;
          for (int k = Math.Max(-radius, -at); k <= Math.Min(radius, length - 1 - at); k++) {
            sum += from[start + (at + k) * step] * weights[k + radius];
          }
          to[start + at * step] = sum;
        }
      }
      return to;
    }

    /// <inheritdoc/>
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    // A text for screen readers when it has a name of its own (a panel's title); on a button, the button is named.
    private sealed class Peer : FrameworkElementAutomationPeer {
      public Peer(BlurredName owner) : base(owner) { }
      protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
      protected override string GetClassNameCore() => nameof(BlurredName);
      protected override bool IsContentElementCore() => !string.IsNullOrEmpty(GetName());
      protected override bool IsControlElementCore() => !string.IsNullOrEmpty(GetName());
    }
  }
}
