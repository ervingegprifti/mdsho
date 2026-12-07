using System;
using System.Linq;
using System.Windows.Controls;
using MDSHO.ViewModels;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// A clone is told apart by its title-bar icon (the single clone glyph in place of the MDSHO icon; the Clones glyph stays for Clone to all screens), not by " (Clone)" after
  /// its title.
  /// </summary>
  public class CloneTitleIconTests {

    [Fact]
    public void A_clone_shows_the_same_title_as_its_panel_without_the_clone_suffix() {
      using (TempDb db = new TempDb()) {
        AppViewModel app = new AppViewModel();
        PanelViewModel panel = app.AddPanel("TEST", 0, 0);
        panel.Appearance.Title = "Work";
        panel.ClonePanel("TEST", 10, 10);
        PanelViewModel clone = panel.Clones.Single();
        Assert.DoesNotContain("Clone", clone.TitleDisplay);
        Assert.Equal(panel.TitleDisplay, clone.TitleDisplay);
        Assert.Equal("Work", panel.Appearance.Title);
      }
    }

    /// <summary>Shows a real panel and a real clone of it off screen.</summary>
    private static void WithPanelAndClone(Action<PanelView, PanelView, PanelViewModel> check) {
      WpfAppHost.Run(() => {
        using (TempDb db = new TempDb()) {
          AppViewModel appVm = ViewModelFactory.CreateAppViewModel();
          PanelViewModel panelVm = appVm.Panels[0];
          panelVm.ClonePanel("TEST", 10, 10);
          PanelViewModel cloneVm = panelVm.Clones.Single();
          PanelView panelView = new PanelView(panelVm) { ShowActivated = false, ShowInTaskbar = false };
          PanelView cloneView = new PanelView(cloneVm) { ShowActivated = false, ShowInTaskbar = false };
          try {
            foreach (PanelView view in new[] { panelView, cloneView }) {
              view.Show();
              view.Left = -10000;
              view.Top = -10000;
            }
            WpfAppHost.Pump();
            check(panelView, cloneView, panelVm);
          } finally {
            panelView.Close();
            cloneView.Close();
            WpfAppHost.Pump();
          }
        }
      });
    }

    private static TextBlock HeaderIcon(PanelView view) {
      return (TextBlock)view.FindName("TextBlockHeaderIcon");
    }

    [Fact]
    public void A_clone_shows_the_clone_icon_and_a_panel_the_MDSHO_icon() {
      WithPanelAndClone((panelView, cloneView, panelVm) => {
        IconGlyphs icons = panelVm.Appearance.Icons;
        Assert.Equal(icons.MDSHO, HeaderIcon(panelView).Text);
        Assert.Equal(icons.Clone, HeaderIcon(cloneView).Text);
        Assert.NotEqual(icons.Clones, HeaderIcon(cloneView).Text);
      });
    }

    [Theory]
    [InlineData(true, 0xE908)]
    [InlineData(false, 0xE909)]
    public void The_clone_icon_is_the_single_clone_glyph_not_clones(bool solid, int code) {
      WithPanelAndClone((panelView, cloneView, panelVm) => {
        bool before = panelVm.Appearance.SolidIcons;
        try {
          panelVm.Appearance.SolidIcons = solid;
          WpfAppHost.Pump();
          Assert.Equal(char.ConvertFromUtf32(code), HeaderIcon(cloneView).Text);
          Assert.NotEqual(new IconGlyphs(solid).Clones, HeaderIcon(cloneView).Text);
        } finally {
          panelVm.Appearance.SolidIcons = before;
        }
      });
    }

    [Fact]
    public void Changing_solid_icons_raises_PropertyChanged_for_Clone() {
      IconGlyphs icons = new IconGlyphs(true);
      var raised = new System.Collections.Generic.List<string>();
      icons.PropertyChanged += (s, e) => raised.Add(e.PropertyName);
      icons.SolidIcons = false;
      Assert.Contains("Clone", raised);
    }

    [Fact]
    public void The_clone_icon_follows_the_solid_icons_setting() {
      WithPanelAndClone((panelView, cloneView, panelVm) => {
        bool solid = panelVm.Appearance.SolidIcons;
        try {
          panelVm.Appearance.SolidIcons = !solid;
          WpfAppHost.Pump();
          Assert.Equal(new IconGlyphs(!solid).Clone, HeaderIcon(cloneView).Text);
          Assert.Equal(new IconGlyphs(!solid).MDSHO, HeaderIcon(panelView).Text);
        } finally {
          panelVm.Appearance.SolidIcons = solid;
        }
      });
    }

    [Fact]
    public void The_clone_icon_has_the_size_font_and_colour_of_the_MDSHO_icon() {
      WithPanelAndClone((panelView, cloneView, panelVm) => {
        TextBlock normal = HeaderIcon(panelView);
        TextBlock clone = HeaderIcon(cloneView);
        Assert.Equal(normal.FontSize, clone.FontSize);
        Assert.Equal(normal.FontFamily, clone.FontFamily);
        Assert.Equal(normal.Padding, clone.Padding);
        Assert.Equal(normal.Foreground.ToString(), clone.Foreground.ToString());
      });
    }
  }
}
