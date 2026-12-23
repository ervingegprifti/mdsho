using System;
using System.Globalization;
using System.Windows.Data;
using MDSHO.Helpers;
using MDSHO.ViewModels;

namespace MDSHO.Converters {

  /// <summary>Turns <see cref="IconGlyphs.WhatsNew"/> into its centred shape for a menu item's icon.</summary>
  public sealed class WhatsNewShapeConverter : IValueConverter {
    /// <summary>The glyph as a 16 x 16 geometry.</summary>
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) {
      return GlyphIcon.CentredShape(value as string, IconGlyphs.WhatsNewFont);
    }

    /// <summary>Not used.</summary>
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) {
      throw new NotSupportedException();
    }
  }
}
