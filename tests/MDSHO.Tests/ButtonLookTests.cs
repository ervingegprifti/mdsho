using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using MDSHO.Controls;
using MDSHO.Converters;
using MDSHO.Helpers;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// The one look of MDSHO's buttons: Strong (the button Enter presses) and Quiet (every other one), the same size, and one
  /// hover and press for the title bar buttons.
  /// </summary>
  public class ButtonLookTests {
    private static Style App(string key) {
      return Assert.IsType<Style>(Application.Current.FindResource(key));
    }

    private static object SetterOf(Style style, DependencyProperty property) {
      for (Style s = style; s != null; s = s.BasedOn) {
        Setter setter = s.Setters.OfType<Setter>().FirstOrDefault(x => x.Property == property);
        if (setter != null) { return setter.Value; }
      }
      return null;
    }

    private static object TriggerValue(ControlTemplate template, DependencyProperty when, DependencyProperty property) {
      Trigger trigger = template.Triggers.OfType<Trigger>().Single(t => t.Property == when);
      return trigger.Setters.OfType<Setter>().Single(s => s.Property == property).Value;
    }

    private static string KeyOf(object value) {
      return Assert.IsType<DynamicResourceExtension>(value).ResourceKey.ToString();
    }

    private static string Xaml(string name) {
      return File.ReadAllText(Path.Combine(ThirdPartyNoticesTests.RepoRoot(), "src", "MDSHO.App", name));
    }

    private static T Named<T>(FrameworkElement root, string name) where T : class {
      return Assert.IsAssignableFrom<T>(root.FindName(name));
    }

    [Theory]
    [InlineData("StyleStrongButton", "Button")]
    [InlineData("StyleQuietButton", "QuietButton")]
    public void Both_styles_have_one_size_and_their_own_hover_press_and_text(string key, string theme) {
      WpfAppHost.Run(() => {
        Style style = App(key);
        // At least 26 px, not a fixed 26: with 3 px above and below and the 1 px outline, a 16 px line of text fits whole
        // (descenders such as y, g and p included) and sits in the middle.
        Assert.Null(SetterOf(style, FrameworkElement.HeightProperty));
        Assert.Equal(26.0, SetterOf(style, FrameworkElement.MinHeightProperty));
        Assert.Equal(80.0, SetterOf(style, FrameworkElement.MinWidthProperty));
        Assert.Equal(new Thickness(20, 3, 20, 3), SetterOf(style, Control.PaddingProperty));
        Assert.Same(App("StyleFocusRing"), SetterOf(style, FrameworkElement.FocusVisualStyleProperty));
        Assert.Equal("Theme." + theme, KeyOf(SetterOf(style, Control.BackgroundProperty)));
        Assert.Equal("Theme." + theme + "Text", KeyOf(SetterOf(style, Control.ForegroundProperty)));
        ControlTemplate template = (ControlTemplate)SetterOf(style, Control.TemplateProperty);
        Border fill = (Border)template.LoadContent();
        Assert.Equal(new CornerRadius(3), fill.CornerRadius);
        Assert.Equal(new Thickness(0), fill.BorderThickness);
        // The 1 px outline is drawn over the fill (Theme.ButtonBorder / Theme.QuietButtonBorder), so a see-through outline
        // leaves the fill whole.
        Assert.Equal("Theme." + theme + "Border", KeyOf(SetterOf(style, Control.BorderBrushProperty)));
        Border outline = Assert.IsType<Border>(fill.Child);
        Assert.Equal((new CornerRadius(3), new Thickness(1)), (outline.CornerRadius, outline.BorderThickness));
        Assert.IsType<ContentPresenter>(outline.Child);
        Assert.Equal("Theme." + theme + "Hover", KeyOf(TriggerValue(template, UIElement.IsMouseOverProperty, Control.BackgroundProperty)));
        Assert.Equal("Theme." + theme + "Pressed", KeyOf(TriggerValue(template, ButtonBase.IsPressedProperty, Control.BackgroundProperty)));
        // The text keeps its colour: only the background changes.
        Assert.DoesNotContain(template.Triggers.OfType<Trigger>().SelectMany(t => t.Setters.OfType<Setter>()), s => s.Property == Control.ForegroundProperty);
        Button off = new Button { Style = style, IsEnabled = false };
        Assert.Equal(0.4, off.Opacity);
        Assert.Equal(Cursors.Arrow, off.Cursor);
      });
    }

    // Round 8: like Claude's buttons. Light: a near-black main button, a bit lighter on hover, black when pressed. Dark: a
    // near-white one, a bit darker on hover, white when pressed. The quiet ones are white or dark grey with a thin outline.
    [Theory]
    [InlineData(WindowThemeKind.Light, "Button", "#FF141413", "#FF3D3C38", "#FF000000", "#FFFFFFFF", "#00000000")]
    [InlineData(WindowThemeKind.Dark, "Button", "#FFF5F4EF", "#FFDAD9D3", "#FFFFFFFF", "#FF141413", "#00000000")]
    [InlineData(WindowThemeKind.Light, "QuietButton", "#FFFFFFFF", "#FFEAE8DF", "#FFDCD9CE", "#FF141413", "#FFC4BFB0")]
    [InlineData(WindowThemeKind.Dark, "QuietButton", "#FF2B2B2B", "#FF383838", "#FF444444", "#FFECECEC", "#FF505050")]
    public void The_button_colours(WindowThemeKind kind, string key, string normal, string hover, string pressed, string text, string border) {
      WpfAppHost.Run(() => {
        ResourceDictionary theme = new ResourceDictionary { Source = kind == WindowThemeKind.Light ? WindowThemes.LightUri : WindowThemes.DarkUri };
        Assert.Equal(new[] { normal, hover, pressed, text, border },
          new[] { "", "Hover", "Pressed", "Text", "Border" }.Select(s => ((SolidColorBrush)theme["Theme." + key + s])?.Color.ToString()));
      });
    }

    // Round 8: a dialog's footer has the window's own colour (no line above it); the title bars keep the bar colour.
    [Theory]
    [InlineData("MessageWindow.xaml", "ButtonBar")]
    [InlineData("ColorsWindow.xaml", "Footer")]
    [InlineData("RunCommandWindow.xaml", "Footer")]
    [InlineData("RunCommandExamplesWindow.xaml", "Footer")]
    [InlineData("RestoreWindow.xaml", "Footer")]
    [InlineData("ReviewWindow.xaml", "Footer")]
    [InlineData("WhatsNewWindow.xaml", "Footer")]
    [InlineData("AllUpdatesWindow.xaml", "Footer")]
    [InlineData("SettingsWindow.xaml", "Footer")]
    public void A_footer_has_the_window_colour_and_no_line(string file, string name) {
      string tag = Regex.Match(Xaml(file), "<Border x:Name=\"" + name + "\"[^>]*>").Value;
      Assert.Contains("Background=\"{DynamicResource Theme.WindowBackground}\"", tag);
      Assert.DoesNotContain("BorderThickness", tag);
      foreach (string titleBar in new[] { "RunCommandWindow.xaml", "RunCommandExamplesWindow.xaml" }) {
        Assert.Contains("Background=\"{DynamicResource Theme.BarBackground}\"", Regex.Match(Xaml(titleBar), "<Border x:Name=\"TitleBar\"[^>]*>").Value);
      }
      Assert.Contains("Theme.BarBackground", Xaml(Path.Combine("Controls", "DialogTitleBar.xaml")));
    }

    [Fact]
    public void No_other_button_look_is_left() {
      string[] old = { "StyleDarkButton", "StyleLightButton", "StyleSecondaryButton", "StyleSettingsButton", "Theme.SecondaryButton", "Theme.LightButton", "Theme.BarButtonPressed" };
      string folder = Path.Combine(ThirdPartyNoticesTests.RepoRoot(), "src", "MDSHO.App");
      foreach (string file in Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories).Where(f => (f.EndsWith(".xaml") || f.EndsWith(".cs")) && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))) {
        string text = File.ReadAllText(file);
        Assert.All(old, o => Assert.False(text.Contains(o), Path.GetFileName(file) + " still has " + o));
      }
      // Every button of the dialogs has one of the known styles, and none is painted over (that would switch off its hover and press).
      string[] known = { "StyleStrongButton", "StyleQuietButton", "StyleLinkButton", "StyleTitleBarButton", "StyleShortcutBox", "StylePreset" };
      foreach (string window in new[] { "SettingsWindow", "ColorsWindow", "RunCommandWindow", "RunCommandExamplesWindow", "RestoreWindow", "ReviewWindow", "AboutWindow", "WhatsNewWindow", "AllUpdatesWindow" }) {
        foreach (Match m in Regex.Matches(Xaml(window + ".xaml"), "<Button[\\s/][^>]*>")) {
          Assert.True(known.Any(k => m.Value.Contains("{StaticResource " + k + "}")), window + ": " + m.Value);
          Assert.DoesNotContain("Background=", m.Value);
        }
      }
    }

    [Theory]
    [InlineData("ReviewWindow", "ButtonLater", "ButtonRate")]
    [InlineData("WhatsNewWindow", null, "ButtonOk")]
    [InlineData("AllUpdatesWindow", null, "ButtonClose")]
    [InlineData("RestoreWindow", "ButtonBrowse", "ButtonRestore")]
    [InlineData("RestoreWindow", "ButtonCancel", "ButtonRestore")]
    [InlineData("RunCommandWindow", "ButtonCancel", "ButtonSave")]
    [InlineData("RunCommandWindow", "ButtonTestRun", "ButtonSave")]
    [InlineData("RunCommandWindow", "ButtonBrowseProgram", "ButtonSave")]
    [InlineData("RunCommandWindow", "ButtonBrowseFolder", "ButtonSave")]
    [InlineData("RunCommandExamplesWindow", null, "ButtonUse")]
    [InlineData("ColorsWindow", "ButtonDefaultColours", "ButtonApply")]
    [InlineData("ColorsWindow", "ButtonSetAsDefault", "ButtonApply")]
    public void Only_the_Enter_button_of_a_window_is_strong(string window, string quiet, string strong) {
      string xaml = Xaml(window + ".xaml");
      string Tag(string name) => Regex.Match(xaml, "<Button x:Name=\"" + name + "\"[^>]*>").Value;
      Assert.Contains("StyleStrongButton", Tag(strong));
      Assert.Contains("IsDefault=\"True\"", Tag(strong));
      Assert.Single(Regex.Matches(xaml, "StyleStrongButton"));
      if (quiet != null) { Assert.Contains("StyleQuietButton", Tag(quiet)); }
    }

    // Every button of a window, also on the hidden pages.
    private static IEnumerable<Button> ButtonsOf(DependencyObject root) {
      foreach (DependencyObject child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) {
        if (child is Button button) { yield return button; }
        foreach (Button inner in ButtonsOf(child)) { yield return inner; }
      }
    }

    // The buttons whose text does not fit, with the room and the width of the text. Collapsed ones have their set width.
    private static List<string> Clipped(Window window, List<string> measured) {
      window.ShowActivated = window.ShowInTaskbar = false;
      window.WindowStartupLocation = WindowStartupLocation.Manual;
      window.Left = window.Top = -10000;
      window.Show();
      WpfAppHost.Pump();
      List<string> clipped = new List<string>();
      foreach (Button button in ButtonsOf(window)) {
        if (!(button.Style == App("StyleStrongButton") || button.Style == App("StyleQuietButton")) || !(button.Content is string content)) { continue; }
        foreach (string text in button.Name == "ButtonSyncConnect" ? new[] { "Connect...", "Disconnect" } : new[] { content }) {
          TextBlock block = new TextBlock { Text = text.Replace("_", ""), FontFamily = button.FontFamily, FontSize = button.FontSize, FontWeight = button.FontWeight };
          block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
          double width = button.ActualWidth > 0 ? button.ActualWidth : button.Width;
          if (double.IsNaN(width)) { continue; }
          double room = width - button.Padding.Left - button.Padding.Right;
          // The room inside the 1 px outline and the padding.
          double high = (button.ActualHeight > 0 ? button.ActualHeight : button.Height) - button.Padding.Top - button.Padding.Bottom - 2;
          string line = window.GetType().Name + " " + text + ": room " + room + " x " + high + ", text " + block.DesiredSize.Width + " x " + block.DesiredSize.Height;
          measured.Add(line);
          if (block.DesiredSize.Width > room + 0.5 || block.DesiredSize.Height > high + 0.5) { clipped.Add(line); }
          // The footers keep their look: a shown button with no height of its own stays 26 px high.
          if (button.IsVisible && double.IsNaN(button.Height) && Math.Abs(button.ActualHeight - 26) > 0.5) { clipped.Add(line + ", button " + button.ActualHeight + " px high"); }
        }
      }
      window.Close();
      return clipped;
    }

    [Fact]
    public void The_text_of_every_dialog_button_fits() {
      using (TempDb db = new TempDb())
      using (FakeAppServices services = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          PanelViewModel panel = new AppViewModel().AddPanel("TEST", 0, 0);
          panel.NewProcessCommandShortcutCommand.Execute(null);
          RunCommandViewModel command = new RunCommandViewModel(panel.RootShortcuts.Last(), false);
          Action<ShortcutViewModel, bool> oldEditor = ShortcutViewModel.OpenHotkeyEditor;
          ShortcutViewModel.OpenHotkeyEditor = (s, n) => { };
          panel.NewHotkeyShortcutCommand.Execute(null);
          ShortcutViewModel.OpenHotkeyEditor = oldEditor;
          ShortcutViewModel hotkey = panel.RootShortcuts.Last();
          List<string> measured = new List<string>(), clipped = new List<string>();
          foreach (WindowThemeKind kind in new[] { WindowThemeKind.Light, WindowThemeKind.Dark }) {
            WindowThemes.Apply(kind);
            try {
              clipped.AddRange(new Window[] {
                new SettingsWindow(panel), new ColorsWindow(panel), new RunCommandWindow(command), new RunCommandExamplesWindow(command),
                new RestoreWindow(services.Services.Backups), new ReviewWindow(new ReviewPrompt(new FakeClock(), new ScreenSetupTests.FakeTimer(), () => false, p => { }, services.Services.StoreActions, false)),
                new ErrorWindow(new InvalidOperationException("Test")), HotkeyWindow.Create(hotkey, false, null, Array.Empty<RunningApp>()),
                new MessageWindow("T", "H.", "", MDSHO.Common.MessageIcon.Warning, MDSHO.Common.MessageButtons.YesNoCancel, MDSHO.Common.MessageResult.No)
              }.SelectMany(w => Clipped(w, measured)));
            } finally {
              WindowThemes.Apply(WindowThemeKind.Light);
              WpfAppHost.Pump();
            }
          }
          Assert.Contains(measured, m => m.Contains("Disconnect"));
          Assert.True(clipped.Count == 0, string.Join(Environment.NewLine, clipped));
        });
      }
    }

    [Fact]
    public void The_title_bar_buttons_share_one_hover_and_press() {
      WpfAppHost.Run(() => {
        Style style = App("StyleTitleBarButton");
        ControlTemplate template = (ControlTemplate)SetterOf(style, Control.TemplateProperty);
        Assert.Equal("Theme.TitleButtonHover", KeyOf(TriggerValue(template, UIElement.IsMouseOverProperty, Control.BackgroundProperty)));
        Assert.Equal("Theme.TitleButtonPressed", KeyOf(TriggerValue(template, ButtonBase.IsPressedProperty, Control.BackgroundProperty)));
        Assert.Equal(0.4, new Button { Style = style, IsEnabled = false }.Opacity);
        DialogTitleBar bar = new DialogTitleBar();
        Assert.Same(style, Named<Button>(bar, "ButtonClose").Style);
      });
      foreach (string file in new[] { "RunCommandWindow.xaml", "RunCommandExamplesWindow.xaml", "TextEditWindow.xaml", Path.Combine("Controls", "DialogTitleBar.xaml") }) {
        Assert.DoesNotContain("x:Key=\"StyleTitleBarButton\"", Xaml(file));
      }
    }

    [Theory]
    [InlineData("#FFFFFFFF", "#33FFFFFF", "#4CFFFFFF")]
    [InlineData("#FF204060", "#33204060", "#4C204060")]
    public void The_tint_is_the_title_text_colour_see_through(string text, string hover, string pressed) {
      HexToBrushConverter converter = new HexToBrushConverter();
      string Tint(string opacity) => ((SolidColorBrush)converter.Convert(text, typeof(Brush), opacity, System.Globalization.CultureInfo.InvariantCulture)).Color.ToString();
      Assert.Equal((hover, pressed), (Tint("0.2"), Tint("0.3")));
      Assert.Equal(text, ((SolidColorBrush)converter.Convert(text, typeof(Brush), null, System.Globalization.CultureInfo.InvariantCulture)).Color.ToString());
    }

    [Fact]
    public void The_panel_title_bar_buttons_show_a_tint_of_the_title_text_on_hover_and_press_and_the_focus_ring() {
      using (TempDb db = new TempDb())
      using (FakeAppServices services = new FakeAppServices()) {
        WpfAppHost.Run(() => {
          PanelViewModel panel = new AppViewModel().AddPanel("TEST", 0, 0);
          PanelView view = new PanelView(panel) { ShowActivated = false, ShowInTaskbar = false };
          try {
            view.Show();
            view.Left = -10000;
            WpfAppHost.Pump();
            foreach (string key in new[] { "StyleHeaderButton", "StyleHeaderMostRightButton" }) {
              Style style = (Style)view.FindResource(key);
              ControlTemplate template = (ControlTemplate)SetterOf(style, Control.TemplateProperty);
              foreach ((DependencyProperty when, string opacity) in new[] { (UIElement.IsMouseOverProperty, "0.2"), (ButtonBase.IsPressedProperty, "0.3") }) {
                Binding binding = Assert.IsType<Binding>(TriggerValue(template, when, Control.BackgroundProperty));
                Assert.Equal(("Appearance.TitleTextColor", opacity), (binding.Path.Path, binding.ConverterParameter));
              }
              Assert.Same(Application.Current.FindResource("StyleInnerFocusRing"), SetterOf(style, FrameworkElement.FocusVisualStyleProperty));
            }
            Border ring = (Border)((ControlTemplate)SetterOf(App("StyleInnerFocusRing"), Control.TemplateProperty)).LoadContent();
            Assert.Equal((new Thickness(2), new Thickness(0)), (ring.BorderThickness, ring.Margin));
          } finally {
            view.Close();
            WpfAppHost.Pump();
          }
        });
      }
    }
  }
}
