using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using MDSHO.Common;
using MDSHO.Core;
using MDSHO.Editors;
using MDSHO.Helpers;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>
  /// The redacted words of a Note window: bars over them (see <see cref="AvalonNoteEditor.RedactedWords"/>), the menu
  /// items, and showing the words for a while. The words never go to the log, a message or a title.
  /// </summary>
  public partial class TextEditWindow {
    /// <summary>The icon of redaction: a bar, in Segoe UI Symbol.</summary>
    public const string RedactIcon = "▬";

    private AvalonNoteEditor redacting;

    // Called before the text goes in, so a redacted word never shows.
    private void UseRedactions() {
      if (!(this.editor is AvalonNoteEditor note)) {
        return;
      }
      this.redacting = note;
      note.RedactedWords = this.shortcut.RedactedWords;
      note.SameLengthBars = this.shortcut.SameLengthBars;
      PropertyChangedEventHandler changed = (s, e) => {
        if (e.PropertyName == nameof(ShortcutViewModel.RedactedWords)) {
          note.RedactedWords = this.shortcut.RedactedWords;
          if (this.shortcut.RedactedWords.Count == 0) {
            ShowRedacted(false);
          }
          this.WordsWindow?.ShowWords();
        } else if (e.PropertyName == nameof(ShortcutViewModel.SameLengthBars)) {
          note.SameLengthBars = this.shortcut.SameLengthBars;
        }
      };
      this.shortcut.PropertyChanged += changed;
      EventHandler appLeft = (s, e) => ShowRedacted(false);
      if (Application.Current != null) {
        Application.Current.Deactivated += appLeft;
      }
      this.Closed += (s, e) => {
        this.shortcut.PropertyChanged -= changed;
        if (Application.Current != null) {
          Application.Current.Deactivated -= appLeft;
        }
      };
      this.StateChanged += (s, e) => {
        if (this.WindowState == WindowState.Minimized) {
          ShowRedacted(false);
        }
      };
      CoverWhenLeft(this);
      // Where the text menu opens: on a bar it removes the redaction.
      note.Element.PreviewMouseRightButtonUp += (s, e) => this.TextMenuAt = note.GetCharacterIndexFromPoint(e.GetPosition(note.Element), false);
    }

    // ---- Showing the words ----

    /// <summary>True while the redacted words show, in the note and in its list.</summary>
    public bool IsShowingRedacted => this.redacting?.ShowRedacted ?? false;

    /// <summary>Shows the redacted words, or covers them again.</summary>
    public void ToggleShowRedacted() => ShowRedacted(!this.IsShowingRedacted);

    private void ShowRedacted(bool show) {
      if (this.redacting == null || show == this.IsShowingRedacted || (show && this.shortcut.RedactedWords.Count == 0)) {
        return;
      }
      this.redacting.ShowRedacted = show;
      this.WordsWindow?.ShowWords();
    }

    /// <summary>Covers the words of every open note again.</summary>
    public static void CoverAllRedacted() {
      foreach (TextEditWindow window in AllOpen()) {
        window.ShowRedacted(false);
      }
    }

    // Covers the words when the user goes from this window to one that is not the note, its list or a dialog of them.
    private void CoverWhenLeft(Window window) {
      window.SourceInitialized += (s, e) => (PresentationSource.FromVisual(window) as HwndSource)?.AddHook(ActivateWndProc);
    }

    private const int WM_ACTIVATE = 0x0006;

    private IntPtr ActivateWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
      // wParam: 0 in its low half when the window is left. lParam: the window gone to, 0 for another program's.
      if (msg == WM_ACTIVATE && (wParam.ToInt64() & 0xFFFF) == 0 && this.IsShowingRedacted && !BelongsToNote(lParam)) {
        ShowRedacted(false);
      }
      return IntPtr.Zero;
    }

    private bool BelongsToNote(IntPtr window) {
      IntPtr note = new WindowInteropHelper(this).Handle;
      for (int i = 0; i < 20 && window != IntPtr.Zero; i++) {
        if (window == note) {
          return true;
        }
        window = GetWindow(window, GW_OWNER);
      }
      return false;
    }

    private const uint GW_OWNER = 4;

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint which);

    // ---- The menus ----

    /// <summary>
    /// The character that was right-clicked for the text menu, -1 for none; null when the menu opens from the keyboard,
    /// at the caret.
    /// </summary>
    public int? TextMenuAt { get; set; }

    // Redact selected text, or Remove redaction on a bar; Hide redacted words while they show; Redacted words...
    private void AddRedactionItems(ContextMenu menu) {
      string word = RedactedWordHere();
      if (word != null) {
        MenuItem remove = new MenuItem { Header = "Remove redaction", Tag = "RemoveRedaction" };
        remove.Click += (s, e) => RemoveRedaction(word);
        menu.Items.Add(remove);
      } else {
        MenuItem redact = RedactionItem("Redact selected text", "Redact", RedactSelection);
        redact.IsEnabled = NoteRedactions.CanRedact(this.editor.SelectedText);
        menu.Items.Add(redact);
      }
      if (this.IsShowingRedacted) {
        MenuItem hide = new MenuItem { Header = "Hide redacted words", Tag = "HideRedacted" };
        hide.Click += (s, e) => ShowRedacted(false);
        menu.Items.Add(hide);
      }
      MenuItem words = new MenuItem { Header = "Redacted words...", Tag = "RedactedWords" };
      words.Click += (s, e) => OpenRedactedWords();
      menu.Items.Add(words);
    }

    private void AddRedactionGroup(ContextMenu menu) {
      menu.Items.Add(new MenuItem { Header = "Redaction", Tag = "RedactionTitle", IsEnabled = false, Focusable = false, FontWeight = FontWeights.SemiBold });
      MenuItem show = TitleToggle("Show redacted words", "ShowRedacted", "", this.IsShowingRedacted, ToggleShowRedacted);
      show.IsEnabled = this.shortcut.RedactedWords.Count > 0;
      menu.Items.Add(show);
      menu.Items.Add(TitleToggle("All bars the same length", "SameLengthBars", "", this.shortcut.SameLengthBars, ToggleSameLengthBars));
      menu.Items.Add(RedactionItem("Redacted words...", "RedactedWords", OpenRedactedWords));
    }

    private MenuItem RedactionItem(string header, string tag, Action click) {
      MenuItem item = TitleItem(header, tag, RedactIcon, click);
      TextBlock icon = (TextBlock)item.Icon;
      icon.FontFamily = new System.Windows.Media.FontFamily("Segoe UI Symbol");
      icon.TextAlignment = TextAlignment.Center;
      icon.LineHeight = 16;
      icon.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
      return item;
    }

    // The word of the bar the menu opens on: the selected bar, the one clicked, or from the keyboard the one at the caret.
    private string RedactedWordHere() {
      IReadOnlyList<string> words = this.shortcut.RedactedWords;
      if (words.Count == 0) {
        return null;
      }
      string text = this.editor.Text;
      int start = this.editor.SelectionStart, length = this.editor.SelectionLength;
      if (length > 0) {
        return NoteRedactions.Find(text, words).Contains((start, length)) ? NoteRedactions.WordAt(text, words, start) : null;
      }
      return this.TextMenuAt is int at ? NoteRedactions.WordAt(text, words, at)
        : NoteRedactions.WordAt(text, words, start) ?? NoteRedactions.WordAt(text, words, start - 1);
    }

    // ---- Text history ----

    // A note's text with bars for the words redacted now; another text as it is.
    private string CoveredText(string text) => this.kind == TextKind.Note ? NoteRedactions.Cover(text, this.shortcut.RedactedWords) : text;

    // A line of the history menu, with its bars drawn.
    private static MenuItem HistoryItem(string line, object tag) {
      MenuItem item = new MenuItem { Header = line, Tag = tag };
      if (line.IndexOf(NoteRedactions.Bar) >= 0) {
        TextBlock header = new TextBlock();
        BarText.SetText(header, line);
        item.Header = header;
        System.Windows.Automation.AutomationProperties.SetName(item, NoteRedactions.Read(line));
      }
      return item;
    }

    // ---- Changing the list ----

    /// <summary>Redacts the selected text, everywhere in the note.</summary>
    public void RedactSelection() {
      if (this.kind == TextKind.Note && NoteRedactions.CanRedact(this.editor.SelectedText)) {
        AddRedactions(this.editor.SelectedText);
      }
    }

    /// <summary>Adds words to the note's list; false when they could not be saved.</summary>
    public bool AddRedactions(string text) => SaveRedactions(() => this.shortcut.AddRedactions(text));

    /// <summary>Takes a word off the list; asks first while the words are covered.</summary>
    public void RemoveRedaction(string word) {
      if (!this.IsShowingRedacted && !Confirm("Remove redaction", "Remove this redaction?", WhatShows(word))) {
        return;
      }
      SaveRedactions(() => this.shortcut.RemoveRedaction(word));
    }

    /// <summary>Takes every word off the list; always asks first.</summary>
    public void RemoveAllRedactions() {
      int count = this.shortcut.RedactedWords.Count;
      if (count == 1 && !this.IsShowingRedacted) {
        RemoveRedaction(this.shortcut.RedactedWords[0]);
      } else if (count == 1 ? Confirm("Remove redaction", "Remove this redaction?", WhatShows(this.shortcut.RedactedWords[0]))
          : count > 1 && Confirm("Remove all redactions", "Remove all " + count + " redactions?", "All these words will show in the note.")) {
        SaveRedactions(() => this.shortcut.ClearRedactions());
      }
    }

    // Where the word shows once its redaction is gone. Never names the word.
    private string WhatShows(string word) {
      string text = this.editor.Text;
      IReadOnlyList<(int Start, int Length)> places = NoteRedactions.Find(text, new[] { word });
      if (places.Count == 0) {
        return "The word is not in the note now.";
      }
      IReadOnlyList<(int Start, int Length)> still = NoteRedactions.Find(text,
        this.shortcut.RedactedWords.Where(w => !string.Equals(w, word, StringComparison.OrdinalIgnoreCase)).ToList());
      int shows = places.Count(p => !still.Any(b => b.Start <= p.Start && p.Start + p.Length <= b.Start + b.Length));
      return shows == 0 ? "Other redactions still cover the word."
        : "The word will show in " + shows + (shows == 1 ? " place" : " places") + " in the note.";
    }

    private bool Confirm(string caption, string question, string more) {
      using (Dialogs.UseIcons(this.icons.SolidIcons)) {
        return Dialogs.Confirm(question + Environment.NewLine + more, caption);
      }
    }

    private void ToggleSameLengthBars() => SaveRedactions(() => this.shortcut.SaveSameLengthBars(!this.shortcut.SameLengthBars));

    // Saved at once, apart from the text.
    private bool SaveRedactions(Action save) {
      try {
        save();
        return true;
      } catch (Exception ex) {
        AppLog.Warning(null, "The redaction of a note could not be saved: {ErrorType}", ex.GetType().FullName);
        ErrorDialog.ShowDialog("The redaction could not be saved.", ex);
        return false;
      }
    }

    // ---- The list ----

    /// <summary>The open list of this note's redacted words, or null.</summary>
    public RedactedWordsWindow WordsWindow { get; private set; }

    /// <summary>Opens the list beside the note, modal like Note colours, so it is always clear which note it belongs to.</summary>
    public void OpenRedactedWords() {
      if (this.kind != TextKind.Note) {
        return;
      }
      if (this.WordsWindow != null) {
        this.WordsWindow.Activate();
        return;
      }
      try {
        RedactedWordsWindow list = new RedactedWordsWindow(this);
        list.Closed += (s, e) => {
          this.WordsWindow = null;
          this.redacting.FramedWord = null;
        };
        CoverWhenLeft(list);
        DialogPlacement.BesideWindow(list, this, NoteColoursGap);
        this.WordsWindow = list;
        ModalClickFeedback.ShowDialog(list);
      } catch (Exception ex) {
        this.WordsWindow = null;
        ErrorDialog.ShowDialog(ex);
      }
    }

    /// <summary>Frames the bars of one word in the note (null for none).</summary>
    public void FrameWord(string word) => this.redacting.FramedWord = word;
  }
}
