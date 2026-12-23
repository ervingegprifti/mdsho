using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;
using MDSHO.Common;

namespace MDSHO.Controls {

  /// <summary>The changes in the What's new windows: a grey title per kind (New, Changed, Fixed) and its changes as bullets.</summary>
  public sealed class ChangeList : StackPanel {

    /// <summary>Shows <paramref name="groups"/>; the first title starts <paramref name="topGap"/> below what is above it.</summary>
    public void Show(IReadOnlyList<ChangeGroup> groups, double topGap) {
      this.Children.Clear();
      foreach (ChangeGroup group in groups) {
        this.Children.Add(Text(group.Kind.ToString(), 12, FontWeights.SemiBold, "Theme.TextSecondary", new Thickness(0, this.Children.Count == 0 ? topGap : 11, 0, 6)));
        foreach (ChangeItem item in group.Items) {
          this.Children.Add(Bullet(item));
        }
      }
    }

    /// <summary>A text in a theme colour.</summary>
    internal static TextBlock Text(string text, double size, FontWeight weight, string brushKey, Thickness margin) {
      TextBlock block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, Margin = margin, TextWrapping = TextWrapping.Wrap };
      block.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
      return block;
    }

    private static Grid Bullet(ChangeItem item) {
      Grid row = new Grid { Margin = new Thickness(0, 0, 0, 7) };
      row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
      row.ColumnDefinitions.Add(new ColumnDefinition());
      Ellipse dot = new Ellipse { Width = 5, Height = 5, Margin = new Thickness(3, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
      dot.SetResourceReference(Shape.FillProperty, "Theme.Text");
      TextBlock text = Text("", 12, FontWeights.Normal, "Theme.Text", new Thickness(0));
      text.LineHeight = 17;
      foreach (ChangeSpan span in item.Spans) {
        text.Inlines.Add(new Run(span.Text) { FontWeight = span.Bold ? FontWeights.Bold : FontWeights.Normal });
      }
      Grid.SetColumn(text, 1);
      row.Children.Add(dot);
      row.Children.Add(text);
      return row;
    }
  }
}
