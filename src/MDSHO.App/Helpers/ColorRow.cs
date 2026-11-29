using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace MDSHO.Helpers {

  /// <summary>
  /// A row of colour boxes in a menu (Mark, Highlight selected text): which box is current, and a click that closes the menu.
  /// </summary>
  public static class ColorRow {

    /// <summary>True on the box of the button's current mark (the empty box when it has none).</summary>
    public static readonly DependencyProperty IsCurrentProperty = DependencyProperty.RegisterAttached(
      "IsCurrent", typeof(bool), typeof(ColorRow), new PropertyMetadata(false));

    public static bool GetIsCurrent(DependencyObject element) { return (bool)element.GetValue(IsCurrentProperty); }

    public static void SetIsCurrent(DependencyObject element, bool value) { element.SetValue(IsCurrentProperty, value); }

    /// <summary>ShowMark, MarkColor and the box's Tag ("" = no mark) to whether the box is the current mark.</summary>
    public static readonly IMultiValueConverter CurrentConverter = new Current();

    private sealed class Current : IMultiValueConverter {
      public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) {
        bool marked = values.Length > 0 && values[0] is bool b && b;
        string color = values.Length > 1 ? values[1] as string : null;
        string tag = values.Length > 2 ? values[2] as string : null;
        if (string.IsNullOrEmpty(tag)) {
          return !marked;
        }
        return marked && string.Equals(color, tag, StringComparison.OrdinalIgnoreCase);
      }

      public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) {
        throw new NotSupportedException();
      }
    }

    /// <summary>A click on a box closes its menu; the box's command then sets the mark.</summary>
    public static void CloseMenu(object sender, RoutedEventArgs e) {
      for (DependencyObject at = sender as DependencyObject; at != null; at = VisualTreeHelper.GetParent(at) ?? LogicalTreeHelper.GetParent(at)) {
        if (at is ContextMenu menu) {
          menu.IsOpen = false;
          return;
        }
      }
    }
  }
}
