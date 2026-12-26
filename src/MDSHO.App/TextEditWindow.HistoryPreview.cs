using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Editors;
using MDSHO.Helpers;

namespace MDSHO {

  /// <summary>
  /// The Text history menu shows an earlier text while its date is highlighted. It shows in an editor of its own, laid
  /// over the window's editor, which keeps its text, cursor, undo steps and scroll place all the time. So whatever saves
  /// or replaces the text meanwhile (the save timer, a sync, closing, exit) never sees the earlier text.
  /// </summary>
  public partial class TextEditWindow {
    // The layer over the text and its editor; null until a date is highlighted, and again after the menu closed.
    private Grid historyLayer;
    private INoteEditor historyEditor;
    private TextHighlighter historyHighlighter;
    private TextMarkDrawer historyMarks;
    // The earlier text to show, null for the window's own text.
    private HistoryEntry historyWanted;
    private bool historyQueued;

    /// <summary>The editor that shows an earlier text now; null while the window shows its own text.</summary>
    public INoteEditor HistoryPreview => this.historyLayer?.IsVisible == true ? this.historyEditor : null;

    /// <summary>What lies over the window's text while an earlier text shows, with its highlights and marks.</summary>
    public Grid HistoryPreviewLayer => this.historyLayer;

    // Shows an earlier text, or the window's own again (null), once the mouse and the keys are dealt with: moving fast over
    // the dates then shows only the last one.
    private void WantHistory(HistoryEntry entry) {
      this.historyWanted = entry;
      if (this.historyQueued || (entry == null && this.historyLayer == null)) {
        return;
      }
      this.historyQueued = true;
      this.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => {
        this.historyQueued = false;
        ShowWantedHistory();
      }));
    }

    private void ShowWantedHistory() {
      HistoryEntry entry = this.historyWanted;
      if (entry == null) {
        ShowOwnText();
        if (!this.historyMenuOpen) {
          RemoveHistoryLayer();
        }
        return;
      }
      if (this.historyLayer == null) {
        AddHistoryLayer();
      }
      if (!this.historyEditor.Element.IsLoaded) {
        // Its Loaded event shows the text.
        return;
      }
      try {
        ShowEarlierText(entry.Text ?? "");
      } catch (Exception ex) {
        // The window's own text is better than a broken look at an earlier one. Never the text in the log.
        AppLog.Warning(null, "An earlier text could not be shown: {ErrorType}", ex.GetType().FullName);
        EndHistoryPreview();
      }
    }

    // True while a menu with the dates is open: the layer is kept for the next date.
    private bool historyMenuOpen;

    /// <summary>Shows the window's own text at once and lets go of the earlier one.</summary>
    private void EndHistoryPreview() {
      this.historyWanted = null;
      ShowOwnText();
      RemoveHistoryLayer();
    }

    private void ShowOwnText() {
      if (this.historyLayer != null) {
        this.historyLayer.Visibility = Visibility.Hidden;
      }
      ShowOwnLayers(true);
    }

    // The window's text goes out of sight without losing the keyboard or its layout, as a hidden or collapsed editor
    // would: a note's background can be see-through, so covering it is not enough.
    private void ShowOwnLayers(bool show) {
      foreach (UIElement part in new[] { this.editor.Element, this.LineLayer, this.HighlightLayer, this.MarkLayer }) {
        if (show) {
          part.ClearValue(OpacityProperty);
        } else {
          part.Opacity = 0;
        }
      }
    }

    private void ShowEarlierText(string text) {
      INoteEditor shown = this.historyEditor;
      // The words first, so a redacted one never shows.
      ShowHistoryLook();
      shown.FontFamily = this.editor.FontFamily;
      shown.FontSize = this.editor.FontSize;
      shown.WrapText = this.editor.WrapText;
      if (this.historyMarks != null) {
        this.historyMarks.Show = this.IsShowMarks;
      }
      shown.Text = text;
      this.historyLayer.Visibility = Visibility.Visible;
      ShowOwnLayers(false);
      shown.Element.UpdateLayout();
      // Where the window's text is scrolled to, then to the first place that differs when that is out of view.
      shown.ScrollToVerticalOffset(this.editor.VerticalOffset);
      shown.ScrollToHorizontalOffset(this.editor.HorizontalOffset);
      shown.Element.UpdateLayout();
      int at = TextHistory.FirstDifference(this.editor.Text, text);
      if (at >= 0) {
        ScrollToDifference(shown, at);
      }
    }

    // Leaves the text where it is when the place is in view; else a third down the window, so what comes before shows too.
    private static void ScrollToDifference(INoteEditor shown, int index) {
      double top = shown.VerticalOffset, left = shown.HorizontalOffset;
      // Twice, since showing lines for the first time can change their height and so the place.
      for (int pass = 0; pass < 2; pass++) {
        Rect place = shown.GetRectFromCharacterIndex(index), area = shown.TextAreaIn(shown.Element);
        if (place.IsEmpty || area.IsEmpty) {
          return;
        }
        double down = place.Top - area.Top, right = place.X - area.Left;
        if (down < 0 || place.Bottom > area.Bottom) {
          top = Math.Max(0, shown.VerticalOffset + down - area.Height / 3);
        }
        if (right < 0 || right > area.Width - 1) {
          right += shown.HorizontalOffset;
          left = right < area.Width * 0.9 ? 0 : right - area.Width / 2;
        }
        shown.ScrollToVerticalOffset(top);
        shown.ScrollToHorizontalOffset(left);
        shown.Element.UpdateLayout();
      }
    }

    // The redacted words, always covered here, and the saved highlights; they can change under a preview (a sync).
    private void ShowHistoryLook() {
      if (this.historyEditor is AvalonNoteEditor note) {
        note.RedactedWords = this.shortcut.RedactedWords;
        note.SameLengthBars = this.shortcut.SameLengthBars;
        this.historyHighlighter.SavedTerms = this.shortcut.NoteHighlights;
      }
      this.historyHighlighter.Options = this.highlighter.Options;
    }

    private void ShowHistoryLook(object sender, PropertyChangedEventArgs e) => ShowHistoryLook();

    private void AddHistoryLayer() {
      Canvas highlights = new Canvas { ClipToBounds = true }, marksLayer = new Canvas { ClipToBounds = true };
      if (this.kind == TextKind.Note) {
        AvalonNoteEditor note = new AvalonNoteEditor();
        note.ImageLookup = ((AvalonNoteEditor)this.editor).ImageLookup;
        this.historyEditor = note;
        BindNoteColours(note);
      } else {
        this.historyEditor = new TextBoxEditor(new TextBox {
          AcceptsReturn = true, AcceptsTab = true, IsReadOnly = true, IsUndoEnabled = false, BorderThickness = this.TextComment.BorderThickness,
          Padding = this.TextComment.Padding, VerticalScrollBarVisibility = this.TextComment.VerticalScrollBarVisibility
        });
        UseThemeColours(this.historyEditor);
      }
      System.Windows.Automation.AutomationProperties.SetName(this.historyEditor.Element, "Earlier text");
      // Only to look at: no mouse, and no stop for the Tab key.
      this.historyLayer = new Grid { IsHitTestVisible = false, Visibility = Visibility.Hidden };
      KeyboardNavigation.SetTabNavigation(this.historyLayer, KeyboardNavigationMode.None);
      this.historyLayer.Children.Add(this.historyEditor.Element);
      this.historyLayer.Children.Add(highlights);
      this.historyLayer.Children.Add(marksLayer);
      this.historyHighlighter = new TextHighlighter(this.historyEditor, highlights);
      this.historyMarks = this.kind == TextKind.Note ? new TextMarkDrawer(this.historyEditor, marksLayer, this.TitleBar) : null;
      this.historyEditor.Element.Loaded += (s, e) => WantHistory(this.historyWanted);
      this.shortcut.PropertyChanged += ShowHistoryLook;
      this.Body.Children.Add(this.historyLayer);
    }

    private void RemoveHistoryLayer() {
      if (this.historyLayer == null) {
        return;
      }
      this.shortcut.PropertyChanged -= ShowHistoryLook;
      this.Body.Children.Remove(this.historyLayer);
      this.historyLayer = null;
      this.historyEditor = null;
      this.historyHighlighter = null;
      this.historyMarks = null;
    }
  }
}
