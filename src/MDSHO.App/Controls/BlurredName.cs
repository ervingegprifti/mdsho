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
  /// real name, only the stand-in from <see cref="NameBlurs.StandIn"/>, which is as long as the name and has its
  /// capitals, digits and spaces. Each letter is blurred once and shared; a name's picture is put together from those (no
  /// blur effect, which a panel, a transparent window, would draw again and again).
  /// </summary>
  public sealed class BlurredName : Control {
    // Under each letter of a stand-in lies another one: a blurred letter alone can still be read.
    private static readonly Dictionary<char, char> Under = new Dictionary<char, char> {
      ['n'] = 'o', ['e'] = 'u', ['a'] = 'c', ['s'] = 'z', ['k'] = 'd', ['t'] = 'l',
      ['R'] = 'E', ['N'] = 'S', ['S'] = 'B', ['T'] = 'P', ['A'] = 'K', ['E'] = 'H',
      ['3'] = '8', ['5'] = '2', ['6'] = '9', ['4'] = '0', ['-'] = '/'
    };
    // At 12 px text; other sizes in proportion.
    private const double SigmaAt12 = 3;
    private const int MaxPictures = 256;

    private readonly record struct LetterKey(char Letter, double FontSize, double Scale);
    private readonly record struct PictureKey(string StandIn, double FontSize, double Scale, Color Color);
    private sealed record Mask(int Width, int Height, byte[] Alpha);
    // The width of each letter in text of 1 px.
    private static readonly Dictionary<char, double> Widths = new Dictionary<char, double>();
    private static readonly Dictionary<LetterKey, Mask> Letters = new Dictionary<LetterKey, Mask>();
    private static readonly Dictionary<PictureKey, BitmapSource> Pictures = new Dictionary<PictureKey, BitmapSource>();

    /// <summary>How many pictures are kept.</summary>
    public static int PictureCount => Pictures.Count;

    /// <summary>Dependency property of StandIn.</summary>
    public static readonly DependencyProperty StandInProperty = DependencyProperty.Register(nameof(StandIn), typeof(string), typeof(BlurredName),
      new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>The made-up letters it draws (never the name itself); nothing for null or "".</summary>
    public string StandIn { get { return (string)GetValue(StandInProperty); } set { SetValue(StandInProperty, value); } }

    static BlurredName() {
      FocusableProperty.OverrideMetadata(typeof(BlurredName), new FrameworkPropertyMetadata(false));
    }

    /// <inheritdoc/>
    // A little less than a line of text, so a row keeps its height.
    protected override Size MeasureOverride(Size constraint) => new Size(WidthOf(this.StandIn, this.FontSize), this.FontSize * 1.3);

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext dc) {
      if (string.IsNullOrEmpty(this.StandIn) || this.Foreground is not SolidColorBrush brush) {
        return;
      }
      BitmapSource picture = Picture(this.StandIn, brush.Color, this.FontSize, VisualTreeHelper.GetDpi(this).DpiScaleX);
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

    /// <summary>How wide a stand-in is: as wide as its letters are in normal text.</summary>
    public static double WidthOf(string standIn, double fontSize) {
      double width = 0;
      foreach (char letter in standIn ?? "") {
        width += WidthOf(letter);
      }
      return width * fontSize;
    }

    private static double WidthOf(char letter) {
      if (!Widths.TryGetValue(letter, out double width)) {
        Widths[letter] = width = Drawing(letter, FontWeights.Normal, 100, 1).WidthIncludingTrailingWhitespace / 100;
      }
      return width;
    }

    private static FormattedText Drawing(char letter, FontWeight weight, double fontSize, double scale) =>
      new FormattedText(letter.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal), fontSize, Brushes.Black, scale);

    /// <summary>The blurred stand-in in a colour, for a text size and a screen scale (1 = 100%); kept for the next time.</summary>
    public static BitmapSource Picture(string standIn, Color color, double fontSize, double scale) {
      PictureKey key = new PictureKey(standIn, fontSize, scale, color);
      if (Pictures.TryGetValue(key, out BitmapSource picture)) {
        return picture;
      }
      if (Pictures.Count >= MaxPictures) {
        // Dragging in the colour picker makes many colours; the ones in use are quickly made again.
        Pictures.Clear();
      }
      Mask mask = MakeMask(standIn, fontSize, scale);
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
      Pictures[key] = picture;
      return picture;
    }

    // The blurred letters beside each other. Where two fade into each other they add up, as if blurred together.
    private static Mask MakeMask(string standIn, double fontSize, double scale) {
      double pad = Pad(fontSize);
      int w = PixelsAcross(WidthOf(standIn, fontSize), pad, scale) + 1, h = PixelsAcross(fontSize + 4, pad, scale);
      byte[] all = new byte[w * h];
      double at = 0;
      foreach (char letter in standIn) {
        if (letter != ' ') {
          Mask one = Letter(new LetterKey(letter, fontSize, scale));
          int left = (int)Math.Round(at * scale);
          for (int y = 0; y < h; y++) {
            for (int x = 0; x < one.Width && left + x < w; x++) {
              int i = y * w + left + x;
              all[i] = (byte)Math.Min(255, all[i] + one.Alpha[y * one.Width + x]);
            }
          }
        }
        at += WidthOf(letter) * fontSize;
      }
      return new Mask(w, h, all);
    }

    private static int PixelsAcross(double length, double pad, double scale) => (int)Math.Ceiling((length + 2 * pad) * scale);

    private static Mask Letter(LetterKey key) {
      if (!Letters.TryGetValue(key, out Mask mask)) {
        if (Letters.Count >= MaxPictures) {
          Letters.Clear();
        }
        Letters[key] = mask = MakeLetter(key);
      }
      return mask;
    }

    private static Mask MakeLetter(LetterKey key) {
      double pad = Pad(key.FontSize), width = WidthOf(key.Letter) * key.FontSize;
      DrawingVisual visual = new DrawingVisual();
      using (DrawingContext dc = visual.RenderOpen()) {
        foreach (char letter in new[] { key.Letter, Under[key.Letter] }) {
          FormattedText text = Drawing(letter, FontWeights.Bold, key.FontSize, key.Scale);
          // Both stretched to the same width, on the same line.
          dc.PushTransform(new TranslateTransform(pad, pad + key.FontSize - text.Baseline));
          dc.PushTransform(new ScaleTransform(width / text.WidthIncludingTrailingWhitespace, 1));
          dc.DrawText(text, new Point(0, 0));
          dc.Pop();
          dc.Pop();
        }
      }
      int w = PixelsAcross(width, pad, key.Scale), h = PixelsAcross(key.FontSize + 4, pad, key.Scale);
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
