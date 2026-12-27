using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MDSHO.Core;
using MDSHO.ViewModels;

namespace MDSHO {

  /// <summary>
  /// Redacted words...: the list of one note's redacted words, modal, beside the note. The words are
  /// bars here too until ● beside Word shows them, here and in the note. One list per note (see
  /// <see cref="TextEditWindow.OpenRedactedWords"/>).
  /// </summary>
  public partial class RedactedWordsWindow : Window {

    /// <summary>One row. It holds the text of the word only while the words show.</summary>
    public sealed record Row(int Number, string Shown, int Places, string Cross) {
      public Visibility BarVisibility => this.Shown == null ? Visibility.Visible : Visibility.Collapsed;
      public Visibility WordVisibility => this.Shown == null ? Visibility.Collapsed : Visibility.Visible;
      public string RemoveName => "Remove redaction " + this.Number;
    }

    private readonly TextEditWindow note;
    private readonly IconGlyphs icons = new IconGlyphs(true);
    // The words are counted again shortly after the last change of the text.
    private readonly DispatcherTimer countTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
    private IReadOnlyList<string> words = Array.Empty<string>();

    public RedactedWordsWindow(TextEditWindow note) {
      this.note = note ?? throw new ArgumentNullException(nameof(note));
      InitializeComponent();
      // The ▬ of the menus as a shape: as a character it sits below the middle of the bar.
      this.TitleBar.Shape = new System.Windows.Media.RectangleGeometry(new Rect(1, 4, 14, 10));
      this.TitleBar.CloseGlyph = this.icons.Times;
      this.TitleBar.Rest = " - Redacted words";
      this.CrossAll.Text = this.icons.Times;
      ShowTitle();
      // The note's title follows a rename and Blur first.
      note.NameTitle.Shown += ShowTitle;
      EventHandler<Editors.EditorTextChangedEventArgs> typed = (s, e) => {
        this.countTimer.Stop();
        this.countTimer.Start();
      };
      note.Editor.TextChanged += typed;
      this.countTimer.Tick += (s, e) => CountPlaces();
      this.Closed += (s, e) => {
        this.countTimer.Stop();
        note.NameTitle.Shown -= ShowTitle;
        note.Editor.TextChanged -= typed;
      };
      // The header keeps clear of the scroll bar, so its columns stay above those of the rows.
      this.ScrollWords.ScrollChanged += (s, e) => this.ColumnScrollBar.Width = new GridLength(Math.Max(0, this.ScrollWords.ActualWidth - this.ScrollWords.ViewportWidth));
      this.ButtonShow.Click += (s, e) => note.ToggleShowRedacted();
      // Enter adds the typed word or does nothing; only Space and the mouse show the words.
      this.ButtonShow.PreviewKeyDown += (s, e) => {
        if (e.Key == Key.Enter) {
          e.Handled = true;
        }
      };
      this.ButtonAll.Click += (s, e) => note.RemoveAllRedactions();
      this.ButtonAdd.Click += (s, e) => Add();
      this.BoxDots.PasswordChanged += (s, e) => ShowCanAdd();
      this.BoxPlain.TextChanged += (s, e) => ShowCanAdd();
      this.PreviewKeyDown += (s, e) => {
        if (e.Key == Key.Escape) {
          e.Handled = true;
          Close();
        }
      };
      this.Loaded += (s, e) => TypedBox.Focus();
      ShowWords();
    }

    private void ShowTitle() {
      bool blurred = this.note.NameTitle.IsBlurred;
      this.TitleBar.Text = blurred ? "" : this.note.Shortcut.Name;
      this.TitleBar.TextTitleBlur.StandIn = blurred ? MDSHO.Core.NameBlurs.StandIn(this.note.Shortcut.Name, this.note.Shortcut.ID) : null;
      this.TitleBar.TextTitleBlur.Visibility = blurred ? Visibility.Visible : Visibility.Collapsed;
      this.Title = blurred ? "Redacted words" : this.TitleBar.Text + this.TitleBar.Rest;
    }

    // ---- The rows ----

    /// <summary>Shows the note's words again: bars, or the words while they show.</summary>
    public void ShowWords() {
      bool shown = this.note.IsShowingRedacted;
      this.words = this.note.Shortcut.RedactedWords;
      CountPlaces();
      string action = shown ? "Hide words" : "Show words";
      this.ButtonShow.Content = shown ? "○" : "●";
      this.ButtonShow.ToolTip = action;
      AutomationProperties.SetName(this.ButtonShow, action);
      this.ButtonShow.IsEnabled = this.ButtonAll.IsEnabled = this.words.Count > 0;
      ShowBox(shown);
    }

    /// <summary>Counts in how many places each word is in the note's text now.</summary>
    public void CountPlaces() {
      this.countTimer.Stop();
      bool shown = this.note.IsShowingRedacted;
      string text = this.note.Editor.Text;
      List<Row> rows = this.words.Select((w, i) => new Row(i + 1, shown ? w : null, NoteRedactions.Places(text, w), this.icons.Times)).ToList();
      if (this.ListWords.ItemsSource is List<Row> old && old.SequenceEqual(rows)) {
        return;
      }
      bool focused = this.ListWords.IsKeyboardFocusWithin;
      this.ListWords.ItemsSource = rows;
      if (focused) {
        // The button that had the keyboard is gone.
        TypedBox.Focus();
      }
    }

    private string WordOf(object sender) {
      int index = (sender as FrameworkElement)?.DataContext is Row row ? row.Number - 1 : -1;
      return index >= 0 && index < this.words.Count ? this.words[index] : null;
    }

    private void Remove_Click(object sender, RoutedEventArgs e) {
      string word = WordOf(sender);
      if (word != null) {
        this.note.RemoveRedaction(word);
      }
    }

    private void Row_MouseEnter(object sender, MouseEventArgs e) => this.note.FrameWord(WordOf(sender));

    private void Row_MouseLeave(object sender, MouseEventArgs e) => this.note.FrameWord(null);

    // ---- Adding ----

    private bool IsPlain => this.BoxPlain.Visibility == Visibility.Visible;

    private Control TypedBox => this.IsPlain ? this.BoxPlain : this.BoxDots;

    private string Typed => this.IsPlain ? this.BoxPlain.Text : this.BoxDots.Password;

    // Dots while the words are covered; what was typed moves to the other box and leaves nothing behind.
    private void ShowBox(bool plain) {
      this.TextAdd.Text = plain ? "Add a word" : "Add a word (shows as dots)";
      AutomationProperties.SetName(this.BoxDots, "Add a word");
      AutomationProperties.SetName(this.BoxPlain, "Add a word");
      if (plain == this.IsPlain) {
        return;
      }
      string typed = this.Typed;
      bool focused = TypedBox.IsKeyboardFocusWithin;
      this.BoxPlain.Visibility = plain ? Visibility.Visible : Visibility.Collapsed;
      this.BoxDots.Visibility = plain ? Visibility.Collapsed : Visibility.Visible;
      this.BoxPlain.Text = plain ? typed : "";
      this.BoxPlain.IsUndoEnabled = false;
      this.BoxDots.Password = plain ? "" : typed;
      this.BoxPlain.CaretIndex = this.BoxPlain.Text.Length;
      if (focused) {
        TypedBox.Focus();
      }
      ShowCanAdd();
    }

    private void ShowCanAdd() => this.ButtonAdd.IsEnabled = NoteRedactions.CanRedact(this.Typed);

    private void Add() {
      if (!NoteRedactions.CanRedact(this.Typed) || !this.note.AddRedactions(this.Typed)) {
        return;
      }
      this.BoxPlain.Text = "";
      this.BoxDots.Password = "";
      TypedBox.Focus();
    }
  }
}
