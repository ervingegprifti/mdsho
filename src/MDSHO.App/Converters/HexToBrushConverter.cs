using System;
using System.Globalization;
using System.Windows.Data;
using MDSHO.Common;

namespace MDSHO.Converters {

  /// <summary>Turns a view model colour ("#AARRGGBB") into a brush; an invalid colour gives white. A parameter such as "0.2" makes it see-through.</summary>
  public sealed class HexToBrushConverter : IValueConverter {
    /// <summary>The brush of the colour.</summary>
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) {
      System.Windows.Media.SolidColorBrush brush = (value as string).ToSolidColorBrush();
      if (parameter is string opacity) {
        return brush.WithAlpha((byte)(brush.Color.A * double.Parse(opacity, CultureInfo.InvariantCulture)));
      }
      return brush;
    }

    /// <summary>Not used: the binding is one way.</summary>
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) {
      throw new NotSupportedException();
    }
  }
}
