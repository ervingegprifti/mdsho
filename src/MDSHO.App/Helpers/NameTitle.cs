using System;
using System.Windows;
using System.Windows.Controls;
using MDSHO.Controls;
using MDSHO.Core;
using MDSHO.ViewModels;

namespace MDSHO.Helpers {

  /// <summary>
  /// The name of a button in the title of its window. While the name is blurred in the panel, the title bar shows the
  /// blurred stand-in and the window's own title (taskbar, Alt+Tab, screen readers) says only the kind of window. It
  /// follows Blur and Unblur, moves and syncs while the window is open.
  /// </summary>
  internal sealed class NameTitle {
    private readonly Window window;
    private readonly TextBlock title;
    private readonly BlurredName blur;
    private readonly ShortcutViewModel shortcut;
    private readonly string kind;
    private readonly string suffix;
    private readonly Func<string> getName;

    /// <param name="window">The window.</param>
    /// <param name="title">The text in its title bar.</param>
    /// <param name="blur">The blurred stand-in beside it.</param>
    /// <param name="shortcut">The button the window belongs to.</param>
    /// <param name="kind">What the window's title says while the name is blurred, e.g. "Note".</param>
    /// <param name="getName">The name to show.</param>
    /// <param name="suffix">Follows the name or kind in the window's title, not in its title bar.</param>
    public NameTitle(Window window, TextBlock title, BlurredName blur, ShortcutViewModel shortcut, string kind, Func<string> getName, string suffix = "") {
      this.window = window;
      this.title = title;
      this.blur = blur;
      this.shortcut = shortcut;
      this.kind = kind;
      this.getName = getName;
      this.suffix = suffix;
      this.IsBlurred = shortcut.IsNameBlurred;
      Show();
      if (shortcut.AppViewModel is AppViewModel app) {
        app.NameBlursChanged += Show;
        window.Closed += (s, e) => app.NameBlursChanged -= Show;
      }
    }

    /// <summary>True while the button's name is blurred in the panel.</summary>
    public bool IsBlurred { get; private set; }

    /// <summary>Raised when <see cref="IsBlurred"/> may have changed.</summary>
    public event Action Shown;

    /// <summary>True while the title bar has an edit box in place of the name.</summary>
    public Func<bool> IsRenaming { get; set; } = () => false;

    /// <summary>The name for a message: 'name', or "this button" while it is blurred.</summary>
    public string InText(string name) => this.IsBlurred ? "this button" : "'" + name + "'";

    /// <summary>Shows the name, its stand-in or nothing (an edit box is open).</summary>
    public void Show() {
      // The button as the panel has it now: sync can have built it again. A deleted one keeps the last state.
      if (this.shortcut.InPanel is ShortcutViewModel now) {
        this.IsBlurred = now.IsNameBlurred;
      }
      string name = this.getName() ?? "";
      this.window.Title = (this.IsBlurred ? this.kind : name) + this.suffix;
      this.title.Text = this.IsBlurred ? "" : name;
      this.blur.StandIn = this.IsBlurred ? NameBlurs.StandIn(name, this.shortcut.ID) : null;
      bool renaming = this.IsRenaming();
      this.title.Visibility = renaming || this.IsBlurred ? Visibility.Collapsed : Visibility.Visible;
      this.blur.Visibility = renaming || !this.IsBlurred ? Visibility.Collapsed : Visibility.Visible;
      Shown?.Invoke();
    }
  }
}
