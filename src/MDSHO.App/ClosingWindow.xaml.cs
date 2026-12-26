using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using MDSHO.Common;
using MDSHO.Helpers;

namespace MDSHO {

  /// <summary>
  /// "Closing MDSHO..." and what it is doing, in the centre of the primary screen, while exit takes longer than a second
  /// (see <see cref="ExitFlow"/>). It has no buttons, never takes the focus and is not in the taskbar or Alt+Tab; screen
  /// readers hear it as an announcement.
  /// </summary>
  public partial class ClosingWindow : Window {
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    /// <summary>Creates the window.</summary>
    public ClosingWindow() {
      InitializeComponent();
      this.TitleBar.Glyph = new ViewModels.IconGlyphs(true).MDSHO;
      this.TitleBar.ButtonClose.Visibility = Visibility.Collapsed;
      this.SourceInitialized += (s, e) => {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        // A click on it doesn't take the focus either.
        SetWindowLong(handle, GWL_EXSTYLE, GetWindowLong(handle, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        // Twice: moving to a screen with another scale may change its size in physical pixels.
        Centre();
        Centre();
      };
      this.ContentRendered += (s, e) => Announce();
    }

    private void Centre() {
      ScreenRect area = AppServices.Current.Screens.PrimaryScreen().WorkingArea;
      Rect bounds = DialogPlacement.PhysicalBoundsOf(this);
      if (!bounds.IsEmpty) {
        DialogPlacement.MoveToPhysical(this, new Point(Math.Round(area.X + (area.Width - bounds.Width) / 2), Math.Round(area.Y + (area.Height - bounds.Height) / 2)));
      }
    }

    /// <summary>What MDSHO is doing: "Backing up", say.</summary>
    public string Step {
      get => this.TextStep.Text;
      set {
        this.TextStep.Text = value ?? "";
        AutomationProperties.SetName(this.TextStep, (this.TextHeading.Text + " " + this.TextStep.Text).Trim());
        Announce();
      }
    }

    // Tells screen readers the new text.
    private void Announce() {
      if (this.IsVisible && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) {
        UIElementAutomationPeer.CreatePeerForElement(this.TextStep)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
      }
    }
  }
}
