using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The tooltips (round 8): like Claude's, a near-black box with white text, 6 px corners, padding 8,5, a soft shadow and
  /// text that wraps at 440 px. The same in Light and Dark; in Dark a thin border sets it off from the dark windows.
  /// One implicit style in App.xaml covers every WPF tooltip (the tray icon's is drawn by Windows).
  /// </summary>
  public class ToolTipLookTests {

    private static string AppFile(string name) => File.ReadAllText(Path.Combine(ThirdPartyNoticesTests.RepoRoot(), "src", "MDSHO.App", name));

    private static Style ToolTipStyle() => Assert.IsType<Style>(Application.Current.FindResource(typeof(ToolTip)));

    private static object SetterOf(Style style, DependencyProperty property) =>
      style.Setters.OfType<Setter>().FirstOrDefault(s => s.Property == property)?.Value;

    private static string KeyOf(object value) => Assert.IsType<DynamicResourceExtension>(value).ResourceKey.ToString();

    private static double Luminance(Color c) {
      static double Channel(byte v) {
        double s = v / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
      }
      return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast(Color a, Color b) {
      double la = Luminance(a), lb = Luminance(b);
      return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    [Fact]
    public void One_implicit_style_gives_every_tooltip_the_new_look() {
      WpfAppHost.Run(() => {
        Style style = ToolTipStyle();
        Assert.Equal("Theme.ToolTipBackground", KeyOf(SetterOf(style, Control.BackgroundProperty)));
        Assert.Equal("Theme.ToolTipText", KeyOf(SetterOf(style, Control.ForegroundProperty)));
        Assert.Equal("Theme.ToolTipBorder", KeyOf(SetterOf(style, Control.BorderBrushProperty)));
        Assert.Equal(new Thickness(8, 5, 8, 5), SetterOf(style, Control.PaddingProperty));
        Assert.Equal(12.0, SetterOf(style, Control.FontSizeProperty));
        Assert.Equal(FontWeights.Normal, SetterOf(style, Control.FontWeightProperty));
        // The box sits 6 px inside the popup so its shadow shows; the popup moves 6 px back, so it opens where it did.
        Assert.Equal(-6.0, SetterOf(style, ToolTip.HorizontalOffsetProperty));
        Assert.Equal(-6.0, SetterOf(style, ToolTip.VerticalOffsetProperty));
        ControlTemplate template = Assert.IsType<ControlTemplate>(SetterOf(style, Control.TemplateProperty));
        Border box = Assert.IsType<Border>(template.LoadContent());
        Assert.Equal(new CornerRadius(6), box.CornerRadius);
        Assert.Equal(new Thickness(1), box.BorderThickness);
        Assert.Equal(new Thickness(6), box.Margin);
        Assert.Equal(440.0, box.MaxWidth);
        DropShadowEffect shadow = Assert.IsType<DropShadowEffect>(box.Effect);
        Assert.Equal((10.0, 2.0, 0.3), (shadow.BlurRadius, shadow.ShadowDepth, shadow.Opacity));
      });
    }

    [Theory]
    [InlineData(WindowThemeKind.Light, "#FF141413", "#FFFFFFFF", "#FF141413", "#FFA8A6A0", "#FF3A3A38", "#FFFF8A80")]
    [InlineData(WindowThemeKind.Dark, "#FF141413", "#FFFFFFFF", "#FF3A3A3A", "#FFA8A6A0", "#FF3A3A3A", "#FFFF8A80")]
    public void The_tooltip_colours(WindowThemeKind kind, string back, string text, string border, string secondary, string separator, string error) {
      WpfAppHost.Run(() => {
        ResourceDictionary theme = new ResourceDictionary { Source = kind == WindowThemeKind.Light ? WindowThemes.LightUri : WindowThemes.DarkUri };
        string Hex(string key) => ((SolidColorBrush)theme["Theme.ToolTip" + key])?.Color.ToString();
        Assert.Equal(new[] { back, text, border, secondary, separator, error },
          new[] { Hex("Background"), Hex("Text"), Hex("Border"), Hex("SecondaryText"), Hex("Separator"), Hex("ErrorText") });
        Color fill = ((SolidColorBrush)theme["Theme.ToolTipBackground"]).Color;
        foreach (string key in new[] { "Text", "SecondaryText", "ErrorText" }) {
          Assert.True(Contrast(((SolidColorBrush)theme["Theme.ToolTip" + key]).Color, fill) >= 4.5, key + " is hard to read on the tooltip");
        }
      });
    }

    [Fact]
    public void A_long_plain_tooltip_wraps_and_a_separator_in_one_takes_the_tooltip_colour() {
      WpfAppHost.Run(() => {
        ToolTip tip = new ToolTip { Content = string.Join(" ", Enumerable.Repeat("Brings all panels to the front.", 30)) };
        tip.IsOpen = true;
        try {
          WpfAppHost.Pump();
          TextBlock text = WpfAppHost.VisualDescendants<TextBlock>(tip).Single();
          Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
          Assert.True(tip.ActualWidth <= 440 + 12 + 0.5, "Tooltip width " + tip.ActualWidth);
          Assert.True(text.ActualHeight > 40, "The text did not wrap");
          // The popup is see-through, so the round corners and the shadow show (WPF ties this to HasDropShadow).
          Assert.True(Assert.IsType<System.Windows.Controls.Primitives.Popup>(tip.Parent).AllowsTransparency, "The popup is not see-through");
        } finally {
          tip.IsOpen = false;
        }
        Style separator = Assert.IsType<Style>(ToolTipStyle().Resources[typeof(Separator)]);
        ControlTemplate line = Assert.IsType<ControlTemplate>(SetterOf(separator, Control.TemplateProperty));
        Border drawn = Assert.IsType<Border>(line.LoadContent());
        Assert.Equal(1.0, drawn.Height);
      });
      Assert.Matches(@"<Style TargetType=""Separator"">[\s\S]*Theme.ToolTipSeparator[\s\S]*</Style>", AppFile("App.xaml"));
    }

    [Fact]
    public void The_run_command_error_in_a_panel_tooltip_uses_the_tooltip_error_colour_and_ErrorBrush_is_gone() {
      Assert.Contains("Foreground=\"{DynamicResource Theme.ToolTipErrorText}\"", Regex.Match(AppFile("PanelView.xaml"), "<TextBlock Text=\"\\{Binding ToolTipCommandError\\}\"[^>]*>").Value);
      string folder = Path.Combine(ThirdPartyNoticesTests.RepoRoot(), "src", "MDSHO.App");
      foreach (string file in Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories).Where(f => (f.EndsWith(".xaml") || f.EndsWith(".cs")) && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))) {
        Assert.DoesNotContain("ErrorBrush", File.ReadAllText(file));
      }
    }
  }
}
