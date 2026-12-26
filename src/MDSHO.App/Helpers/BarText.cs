using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Shapes;
using MDSHO.Core;

namespace MDSHO.Helpers {

  /// <summary>
  /// One line of a note's text outside the note (the panel tooltip, Text history): a text block that draws a bar for
  /// each covered word (see <see cref="NoteRedactions.Cover"/>), in the colour of its text.
  /// </summary>
  public static class BarText {
    /// <summary>The size of a bar.</summary>
    public const double Width = 54, Height = 12;

    /// <summary>The covered text of a text block.</summary>
    public static readonly DependencyProperty TextProperty =
      DependencyProperty.RegisterAttached("Text", typeof(string), typeof(BarText), new PropertyMetadata(null, (o, e) => Show(o as TextBlock, (string)e.NewValue)));

    public static string GetText(DependencyObject o) => (string)o.GetValue(TextProperty);

    public static void SetText(DependencyObject o, string value) => o.SetValue(TextProperty, value);

    private static void Show(TextBlock block, string text) {
      if (block == null) {
        return;
      }
      text ??= "";
      if (text.IndexOf(NoteRedactions.Bar) < 0) {
        block.ClearValue(AutomationProperties.NameProperty);
        block.Text = text;
        return;
      }
      AutomationProperties.SetName(block, NoteRedactions.Read(text));
      block.Inlines.Clear();
      string[] parts = text.Split(NoteRedactions.Bar);
      for (int i = 0; i < parts.Length; i++) {
        if (i > 0) {
          Rectangle bar = new Rectangle { Width = Width, Height = Height, RadiusX = 1, RadiusY = 1 };
          bar.SetBinding(Shape.FillProperty, new Binding(nameof(TextBlock.Foreground)) { Source = block });
          block.Inlines.Add(new InlineUIContainer(bar) { BaselineAlignment = BaselineAlignment.Center });
        }
        if (parts[i].Length > 0) {
          block.Inlines.Add(new Run(parts[i]));
        }
      }
    }
  }
}
