using System;
using System.Windows;
using System.Windows.Controls;
using MDSHO.Common;
using MDSHO.Helpers;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>Opening and copying the links of a Note window.</summary>
  public partial class TextEditWindow {
    /// <summary>Opens a web address in the browser. Tests replace it.</summary>
    public static Action<string> OpenLink = address => AppServices.Current.Shell.OpenUrl(address);

    /// <summary>Says that a link could not be opened. Tests replace it.</summary>
    public static Action<Window> LinkNotOpened = AppMessages.LinkNotOpened;

    private void OpenLinkOrSay(string address) {
      try {
        OpenLink(address);
      } catch (Exception ex) {
        // Only the kind of error: its message holds the address, which is the note's own text.
        AppLog.Information("A link in a note could not be opened: {Kind}", ex.GetType().Name);
        LinkNotOpened(this);
      }
    }

    // The link the menu opens on: the one clicked, or from the keyboard the one at the caret.
    private void AddLinkItems(ContextMenu menu) {
      int caret = this.editor.SelectionStart;
      string link = this.editor.LinkAt(this.TextMenuAt ?? caret);
      if (link.Length == 0 && this.TextMenuAt == null) {
        link = this.editor.LinkAt(caret - 1);
      }
      if (link.Length == 0) {
        return;
      }
      menu.Items.Add(TitleItem("Open link", "OpenLink", this.icons.Globe, () => OpenLinkOrSay(link)));
      menu.Items.Add(TitleItem("Copy link", "CopyLink", this.icons.Copy, () => ShortcutViewModel.CopyText(link)));
      menu.Items.Add(new Separator());
    }
  }
}
