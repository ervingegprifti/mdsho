using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;
using MDSHO.Common;

namespace MDSHO.Controls {

  /// <summary>The changes in the What's new windows: a grey title per kind (New, Changed, Fixed) and its changes as bullets.</summary>
  public sealed class ChangeList : StackPanel {

    /// <summary>Shows <paramref name="groups"/>; the first title starts <paramref name="topGap"/> below what is above it.</summary>
    public void Show(IReadOnlyList<ChangeGroup> groups, double topGap) {
      Show(groups, topGap, 11, 6, false);
    }

    /// <summary>Shows <paramref name="groups"/> a little closer together, with the exact version on the right of each change.</summary>
    public void ShowWithVersions(IReadOnlyList<ChangeGroup> groups) {
      Show(groups, 12, 5, 7, true);
    }

    private void Show(IReadOnlyList<ChangeGroup> groups, double topGap, double groupGap, double titleGap, bool withVersions) {
      this.Children.Clear();
      foreach (ChangeGroup group in groups) {
        TextBlock title = Text(group.Kind.ToString(), 12, FontWeights.SemiBold, "Theme.TextSecondary", new Thickness(0, this.Children.Count == 0 ? topGap : groupGap, 0, titleGap));
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        this.Children.Add(title);
        foreach (ChangeItem item in group.Items) {
          Grid row = Bullet(item);
          if (withVersions) {
            AddVersion(row, item);
          }
          this.Children.Add(row);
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

    // The version in small on the change's first line. A screen reader reads it with the change, not by itself.
    private static void AddVersion(Grid row, ChangeItem item) {
      row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      TextBlock version = new SilentText { Text = item.Version.ToString(), FontSize = 11, LineHeight = 17, Margin = new Thickness(14, 1, 0, -1), VerticalAlignment = VerticalAlignment.Top };
      version.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextSecondary");
      Grid.SetColumn(version, 2);
      row.Children.Add(version);
      AutomationProperties.SetName(row.Children[1], item.Text + " Version " + item.Version);
    }

    /// <summary>A text screen readers skip.</summary>
    private sealed class SilentText : TextBlock {
      protected override AutomationPeer OnCreateAutomationPeer() {
        return null;
      }
    }
  }
}
