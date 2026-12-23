using System;
using System.Linq;
using System.Windows;
using MDSHO.Common;
using MDSHO.Controls;
using MDSHO.Helpers;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>
  /// The What's new popup after an update (see <see cref="WhatsNewPrompt"/>): every change since the old version. Opens
  /// without taking the focus where the review prompt does: beside the panel used last, or bottom-right of the primary screen.
  /// </summary>
  public partial class WhatsNewWindow : Window {
    /// <summary>The greatest height; a longer list scrolls. Less on a small screen.</summary>
    public const double MostHeight = 600;

    /// <summary>Shows the placed window. Tests replace it so no window opens.</summary>
    public static Action<WhatsNewWindow> ShowWindow = window => window.Show();

    /// <summary>Opens the list of all updates. Tests replace it.</summary>
    public static Action OpenAllUpdates = () => AllUpdatesWindow.Open(new IconGlyphs(true));

    /// <summary>True while another MDSHO dialog is open, the review prompt included.</summary>
    public static Func<bool> IsDialogOpen = () => ReviewWindow.IsDialogOpen()
      || Application.Current?.Windows.OfType<ReviewWindow>().Any(w => w.IsVisible) == true;

    /// <summary>Creates the window.</summary>
    public WhatsNewWindow(WhatsNewUpdate update) {
      InitializeComponent();
#if DEBUG
      this.Title += " DEBUG";
#endif
      this.MaxHeight = MostHeight;
      UseIcons(this, this.TitleBar, new IconGlyphs(true));
      this.TextHeading.Text = "MDSHO was updated to " + update.To;
      this.TextSince.Text = "Changes since " + update.From + ":";
      this.Changes.Show(update.Groups, 6);
      // Not DialogKeys.FirstFocus: focusing OK while opening activates the window, which takes the keyboard from a note
      // being typed in. OK gets the focus when the user first clicks the window or switches to it.
      this.Activated += FocusOk;
      this.ButtonOk.Click += (s, e) => Close();
      this.ButtonAllUpdates.Click += (s, e) => {
        Close();
        OpenAllUpdates();
      };
    }

    /// <summary>Gives a What's new window its icon, in the title bar and as the window's own icon, and its close glyph.</summary>
    internal static void UseIcons(Window window, DialogTitleBar bar, IconGlyphs icons) {
      window.Icon = GlyphIcon.CreateCentred(icons.WhatsNew, IconGlyphs.WhatsNewFont);
      bar.Glyph = icons.WhatsNew;
      bar.Shape = GlyphIcon.CentredShape(icons.WhatsNew, IconGlyphs.WhatsNewFont);
      bar.CloseGlyph = icons.Times;
    }

    private void FocusOk(object sender, EventArgs e) {
      this.Activated -= FocusOk;
      this.ButtonOk.Focus();
    }

    /// <summary>Opens the popup beside the panel used last, else bottom-right of the primary screen.</summary>
    public static void ShowFor(WhatsNewUpdate update) {
      WhatsNewWindow window = new WhatsNewWindow(update);
      Window panel = ReviewWindow.LastUsedPanel();
      ScreenInfo screen = panel != null ? DialogPlacement.ScreenOf(panel) : DialogPlacement.PrimaryScreen();
      window.MaxHeight = Math.Min(MostHeight, screen.WorkingArea.Height / screen.Scale - 2 * PanelView.DialogGap);
      if (panel != null) {
        DialogPlacement.BesideWindow(window, panel, PanelView.DialogGap);
      } else {
        DialogPlacement.BottomRightOfPrimary(window, PanelView.DialogGap);
      }
      ShowWindow(window);
    }
  }
}
