using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace MDSHO.Controls {

  /// <summary>The focus ring of a button, drawn at once (Windows draws it only after a key).</summary>
  public class FocusRing : Adorner {
    private readonly Control ring;

    /// <summary>The ring around <paramref name="element"/>.</summary>
    public FocusRing(UIElement element) : base(element) {
      this.IsHitTestVisible = false;
      this.ring = new Control { Style = (Style)Application.Current.FindResource("StyleFocusRing"), Focusable = false };
      AddVisualChild(this.ring);
    }

    /// <inheritdoc/>
    protected override int VisualChildrenCount => 1;

    /// <inheritdoc/>
    protected override Visual GetVisualChild(int index) {
      return this.ring;
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size constraint) {
      this.ring.Measure(this.AdornedElement.RenderSize);
      return this.AdornedElement.RenderSize;
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize) {
      this.ring.Arrange(new Rect(finalSize));
      return finalSize;
    }
  }
}
