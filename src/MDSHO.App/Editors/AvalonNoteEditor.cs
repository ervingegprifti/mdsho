using System;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using MDSHO.Core;
using EditingCommands = System.Windows.Documents.EditingCommands;

namespace MDSHO.Editors {

  /// <summary>
  /// An <see cref="INoteEditor"/> over AvalonEdit, for the Note window. AvalonEdit is a code editor, so most of this
  /// makes it look and behave like the text box a note had before (and a comment and a snippet still have).
  /// </summary>
  public sealed partial class AvalonNoteEditor : INoteEditor {
    private static readonly ICommand[] CodeCommands = typeof(AvalonEditCommands).GetMembers(BindingFlags.Static | BindingFlags.Public)
      .Select(m => (m as PropertyInfo)?.GetValue(null) ?? (m as FieldInfo)?.GetValue(null)).OfType<ICommand>().ToArray();

    // A text box keeps 2 px free left and right of its text, inside the padding.
    private const double TextMargin = 2;
    // How far a text box scrolls sideways in one step.
    private const double SidewaysStep = 16;
    // The see-through highlight a text box draws over its selected text.
    private const double SelectionOpacity = 0.4;

    private readonly NoteTextEditor box;
    private readonly TextArea area;
    private readonly TextView view;
    private readonly AvalonRows rows;
    private readonly AvalonHeights heights;
    private readonly NoteImageGenerator images;
    private readonly RedactionBarGenerator bars;
    private readonly System.Windows.Threading.DispatcherTimer blinkTimer;
    // The place last scrolled to, and where that left the view; null after nothing was.
    private (int Index, Vector Offset)? shown;
    private string text = "";
    private (int Start, int Length, BlockSelection Block) reportedSelection;
    private bool changed;
    private int removed;
    private bool selectionMoved;
    // True while the last change was typing that the next letter joins in one undo step.
    private bool typingRun;
    private bool typing;

    /// <summary>Where Paste reads from. Tests replace it, so the real clipboard stays untouched.</summary>
    public Func<IDataObject> ClipboardSource = Clipboard.GetDataObject;

    /// <summary>Where Copy and Cut write to. Tests replace it, so the real clipboard stays untouched.</summary>
    public Action<IDataObject> ClipboardTarget = data => Clipboard.SetDataObject(data, true);

    /// <summary>Says why a pasted picture did not go in. The window shows it; tests listen.</summary>
    public Action<string> ImageRefused = message => { };

    /// <summary>The most bytes of PNG the images of the note may take together.</summary>
    public long MaxNoteBytes = NoteImageLimits.MaxNoteBytes;

    public AvalonNoteEditor() {
      this.box = new NoteTextEditor {
        BorderThickness = new Thickness(0),
        Padding = new Thickness(20),
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Cursor = Cursors.IBeam,
        IsTabStop = false
      };
      this.area = this.box.TextArea;
      this.view = this.area.TextView;
      this.blinkTimer = BlinkTimer(this.area);
      this.rows = new AvalonRows(this.view, () => this.box.WordWrap);
      this.heights = new AvalonHeights(this.box, line => this.rows.Know(line), HoldShown, line => this.bars.BarsIn(line));
      this.box.Loaded += (s, e) => this.heights.All();

      TextEditorOptions options = this.box.Options;
      options.EnableHyperlinks = false;
      options.EnableEmailHyperlinks = false;
      options.CutCopyWholeLine = false;
      options.InheritWordWrapIndentation = false;
      options.EnableRectangularSelection = false;
      options.AllowToggleOverstrikeMode = false;
      options.IndentationSize = 1;
      // As many undo steps as a text box keeps.
      int steps = (int)TextBoxBase.UndoLimitProperty.GetMetadata(typeof(System.Windows.Controls.TextBox)).DefaultValue;
      this.box.Document.UndoStack.SizeLimit = steps < 0 ? int.MaxValue : steps;
      this.area.IndentationStrategy = null;
      this.area.SelectionCornerRadius = 0;
      this.area.SelectionBorder = null;
      this.view.Margin = new Thickness(TextMargin, 0, TextMargin, 0);
      this.images = new NoteImageGenerator(this.view);
      this.view.ElementGenerators.Add(this.images);
      this.bars = new RedactionBarGenerator(this.box, () => this.Typeface, () => PictureRoom(), InShownSelection);
      this.view.ElementGenerators.Add(this.bars);
      this.box.Covered = Covered;
      TextBoxSelection.Use(this.area, SpaceWidth);
      this.frames = new RedactionFrames(this.view, FramesIn);
      this.images.Room = PictureRoom;
      this.view.SizeChanged += (s, e) => {
        if (e.WidthChanged) {
          // Pictures fit the new width.
          double room = PictureRoom();
          if (room != this.pictureRoom) {
            this.pictureRoom = room;
            this.layoutNumber++;
            if (this.Text.IndexOf(NoteImageText.Marker) >= 0) {
              this.view.Redraw();
            }
          }
          this.rows.Reset();
          this.heights.All();
        }
      };

      WatchDocument();
      WatchSelection();
      UseBlockKeys();
      UseTextBoxKeys();
      UseTextBoxClipboard();
      UseLinks();
      UseBlockMouse();
      UseTextBoxMouse();

      // UI Automation finds the part with the keyboard under the editor's own name and id.
      BindingOperations.SetBinding(this.area, AutomationProperties.NameProperty,
        new Binding { Source = this.box, Path = new PropertyPath(AutomationProperties.NameProperty) });
      BindingOperations.SetBinding(this.area, AutomationProperties.AutomationIdProperty,
        new Binding { Source = this.box, Path = new PropertyPath(FrameworkElement.NameProperty) });

      this.box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => this.ViewChanged?.Invoke(this, EventArgs.Empty)));
      this.box.SizeChanged += (s, e) => this.ViewChanged?.Invoke(this, EventArgs.Empty);
      Watch((s, e) => {
        this.layoutNumber++;
        this.rows.Reset();
        this.view.Redraw();
        this.heights.All();
        this.LayoutChanged?.Invoke(this, EventArgs.Empty);
      }, Control.FontSizeProperty, Control.FontFamilyProperty, Control.FontWeightProperty, TextEditor.WordWrapProperty);
      Watch((s, e) => {
        UseColors();
        this.ColorsChanged?.Invoke(this, EventArgs.Empty);
      }, Control.ForegroundProperty, Control.BackgroundProperty);
      UseColors();
    }

    // Removed when the window closes, since the descriptors would keep the editor alive.
    private void Watch(EventHandler onChange, params DependencyProperty[] properties) {
      foreach (DependencyProperty property in properties) {
        DependencyPropertyDescriptor descriptor = DependencyPropertyDescriptor.FromProperty(property, typeof(TextEditor));
        descriptor.AddValueChanged(this.box, onChange);
        this.box.Unloaded += (s, e) => descriptor.RemoveValueChanged(this.box, onChange);
      }
    }

    public FrameworkElement Element => this.box;

    public UIElement InputElement => this.area;

    // ---- Text, caret and selection ----

    public string Text {
      get => this.text ??= this.box.Document.Text;
      set {
        string next = value ?? "";
        if (next == this.Text) {
          return;
        }
        this.typingRun = false;
        TextDocument document = this.box.Document;
        using (document.RunUpdate()) {
          document.Replace(0, document.TextLength, next);
          this.box.Select(0, 0);
        }
        // As a text box: what a window opens with is not something to undo.
        if (!this.box.IsLoaded) {
          document.UndoStack.ClearAll();
        } else {
          this.box.ScrollToHome();
        }
      }
    }

    public int CaretIndex {
      get => this.SelectionStart;
      set => Select(value, 0);
    }

    public int SelectionStart => Block?.SurroundingSegment.Offset ?? this.box.SelectionStart;

    public int SelectionLength => Block?.SurroundingSegment.Length ?? this.box.SelectionLength;

    public string SelectedText {
      get => Block?.GetText() ?? this.box.SelectedText;
      set {
        string next = value ?? "";
        if (Block != null) {
          int end = ReplaceBlockAtTop(next);
          this.box.Select(end - next.Length, next.Length);
          return;
        }
        int start = this.box.SelectionStart;
        this.typingRun = false;
        using (this.box.Document.RunUpdate()) {
          this.box.Document.Replace(start, this.box.SelectionLength, next);
          this.box.Select(start, next.Length);
        }
      }
    }

    public void Select(int start, int length) {
      if (start < 0) {
        throw new ArgumentOutOfRangeException(nameof(start));
      }
      if (length < 0) {
        throw new ArgumentOutOfRangeException(nameof(length));
      }
      string all = this.Text;
      int from = Whole(all, Math.Min(start, all.Length));
      int to = Whole(all, from + Math.Min(length, all.Length - from));
      // A bar is selected whole or not at all.
      to = this.bars.PastBar(to);
      from = to == from || length == 0 ? to : this.bars.BeforeBar(from);
      this.box.Select(from, to - from);
      this.area.Caret.DesiredXPos = double.NaN;
      ScrollIntoView(to);
    }

    // A place between the two characters of a line end or of a surrogate pair, or inside an image, moves behind them.
    private static int Whole(string all, int index) {
      bool inside = index > 0 && index < all.Length
        && ((all[index - 1] == '\r' && all[index] == '\n') || (char.IsHighSurrogate(all[index - 1]) && char.IsLowSurrogate(all[index])));
      if (inside) {
        return index + 1;
      }
      int image = index > 0 && index < all.Length
        ? all.LastIndexOf(NoteImageText.Marker, index - 1, Math.Min(index, NoteImageText.TokenLength - 1)) : -1;
      return image >= 0 && NoteImageText.IsTokenAt(all, image) ? image + NoteImageText.TokenLength : index;
    }

    /// <summary>Where the pictures of the images come from. Tests replace it.</summary>
    public Func<string, NoteImage> ImageLookup {
      get => this.images.Lookup;
      set {
        this.images.Lookup = value;
        ImagesChanged();
      }
    }

    /// <summary>Draws the images again, looking up those that were missing.</summary>
    public void ImagesChanged() {
      this.layoutNumber++;
      this.images.ForgetMissing();
      this.rows.Reset();
      this.view.Redraw();
      this.heights.All();
    }

    public void SelectAll() => Select(0, this.Text.Length);

    // ---- Redacted words ----

    /// <summary>The words that show as bars wherever they are in the text (see <see cref="NoteRedactions"/>).</summary>
    public System.Collections.Generic.IReadOnlyList<string> RedactedWords {
      get => this.bars.Words;
      set {
        this.bars.Words = value ?? Array.Empty<string>();
        BarsChanged();
      }
    }

    /// <summary>True while the redacted words show as they are.</summary>
    public bool ShowRedacted {
      get => this.bars.ShowWords;
      set {
        if (this.bars.ShowWords != value) {
          this.bars.ShowWords = value;
          BarsChanged();
        }
      }
    }

    /// <summary>True for bars of one length, so they don't tell how long a word is.</summary>
    public bool SameLengthBars {
      get => this.bars.SameLength;
      set {
        if (this.bars.SameLength != value) {
          this.bars.SameLength = value;
          BarsChanged();
        }
      }
    }

    /// <summary>The covered parts of the text in the lines from one place to another, in order.</summary>
    public System.Collections.Generic.IReadOnlyList<(int Start, int Length)> Covered(int first, int end) => this.bars.Between(first, end, this.bars.Words, covered: true);

    private string framedWord;
    private readonly RedactionFrames frames;

    /// <summary>The word whose bars have a frame now (the one under the mouse in the list); null for none.</summary>
    public string FramedWord {
      get => this.framedWord;
      set {
        if (this.framedWord != value) {
          this.framedWord = value;
          this.frames.InvalidateVisual();
        }
      }
    }

    /// <summary>The frames in the whole text: dashed around words that show, solid for <see cref="FramedWord"/>.</summary>
    public System.Collections.Generic.IReadOnlyList<(int Start, int Length, bool Dashed)> Frames => FramesIn(0, this.box.Document.TextLength).ToList();

    private System.Collections.Generic.IEnumerable<(int Start, int Length, bool Dashed)> FramesIn(int first, int end) {
      if (this.bars.ShowWords) {
        foreach ((int start, int length) in this.bars.Between(first, end, this.bars.Words, covered: false)) {
          yield return (start, length, true);
        }
      }
      if (this.framedWord == null) {
        yield break;
      }
      System.Collections.Generic.IReadOnlyList<(int Start, int Length)> bars = Covered(first, end);
      foreach ((int start, int length) in this.bars.Between(first, end, new[] { this.framedWord }, covered: false)) {
        // The whole bar, when the word shares one.
        (int Start, int Length) bar = bars.FirstOrDefault(b => b.Start <= start && start < b.Start + b.Length);
        yield return bar.Length == 0 ? (start, length, false) : (bar.Start, bar.Length, false);
      }
    }

    private void BarsChanged() {
      this.layoutNumber++;
      this.typingRun = false;
      LeaveBars();
      this.rows.Reset();
      this.view.Redraw();
      this.heights.All();
      this.LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    // A change of the text or of the words can leave the caret or an end of the selection inside a bar.
    private void LeaveBars() {
      if (Block != null) {
        // An undo brings back the block there was, but the text can wrap now.
        if (this.box.WordWrap) {
          EndBlock();
        } else {
          LeaveBarsWithBlock();
        }
        return;
      }
      int start = this.box.SelectionStart, end = start + this.box.SelectionLength;
      int to = this.bars.PastBar(end), from = start == end ? to : this.bars.BeforeBar(start);
      if (from != start || to != end) {
        this.box.Select(from, to - from);
        this.area.Caret.DesiredXPos = double.NaN;
      }
    }

    private bool InShownSelection(int start, int length) {
      return this.selectionShown && !this.area.Selection.IsEmpty
        && this.area.Selection.Segments.Any(s => start >= s.StartOffset && start + length <= s.EndOffset);
    }

    public event EventHandler SelectionChanged;

    public event EventHandler<EditorTextChangedEventArgs> TextChanged;

    // One TextChanged per change, however many edits it is made of, and the selection after it.
    private void WatchDocument() {
      TextDocument document = this.box.Document;
      document.Changed += (s, e) => {
        this.text = null;
        this.changed = true;
        this.removed += e.RemovalLength;
        if (!this.typing) {
          this.typingRun = false;
        }
        this.rows.Changed(document, e);
        this.heights.Changed(document, e);
      };
      document.UpdateFinished += (s, e) => {
        LeaveBars();
        UseCaret();
        Report();
      };
    }

    private void WatchSelection() {
      this.area.SelectionChanged += (s, e) => {
        if (Block != null && !this.box.Document.IsInUpdate) {
          LeaveBars();
        }
        if (this.selectionColorsDue && HasSelection) {
          UseColors();
        }
        ReportSelection();
      };
      this.area.Caret.PositionChanged += (s, e) => ReportSelection();
    }

    private void ReportSelection() {
      this.selectionMoved = true;
      if (!this.box.Document.IsInUpdate) {
        UseCaret();
        Report();
      }
    }

    private void Report() {
      if (this.changed) {
        this.changed = false;
        int count = this.removed;
        this.removed = 0;
        this.TextChanged?.Invoke(this, new EditorTextChangedEventArgs(count));
      }
      if (this.selectionMoved) {
        this.selectionMoved = false;
        (int, int, BlockSelection) now = (this.SelectionStart, this.SelectionLength, Block);
        if (now != this.reportedSelection) {
          this.reportedSelection = now;
          this.SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
      }
    }

    // ---- Undo ----

    public bool CanUndo => this.box.CanUndo;

    public bool CanRedo => this.box.CanRedo;

    public bool Undo() {
      this.typingRun = false;
      return this.box.Undo();
    }

    public bool Redo() {
      this.typingRun = false;
      return this.box.Redo();
    }

    // ---- Focus and keys ----

    public bool Focus() => this.area.Focus();

    public bool IsKeyboardFocused => this.area.IsKeyboardFocused;

    public bool TabTypesTab => true;

    private void UseTextBoxKeys() {
      // Letters typed one after the other undo in one step.
      this.area.TextEntering += (s, e) => {
        if (Block != null) {
          if (e.Text.Length > 0) {
            TypeInBlock(e.Text, letters: true);
          }
          e.Handled = true;
          return;
        }
        if (SelectedLineEnd() > 0) {
          TypeBeforeLineEnd(e.Text);
          e.Handled = true;
          return;
        }
        UndoStack undo = this.box.Document.UndoStack;
        if (this.typingRun && this.box.SelectionLength == 0) {
          undo.StartContinuedUndoGroup();
        } else {
          undo.StartUndoGroup();
        }
        this.typing = true;
      };
      this.area.TextEntered += (s, e) => {
        this.typing = false;
        this.typingRun = true;
        this.box.Document.UndoStack.EndUndoGroup();
      };
      this.area.PreviewKeyDown += (s, e) => {
        Key key = e.Key;
        bool moves = key == Key.Left || key == Key.Right || key == Key.Up || key == Key.Down || key == Key.Home
          || key == Key.End || key == Key.PageUp || key == Key.PageDown || key == Key.Back || key == Key.Delete || key == Key.Enter;
        if (moves) {
          this.typingRun = false;
        }
      };

      // Tab and Shift+Tab type a tab over the selection; AvalonEdit would indent lines.
      Replace(EditingCommands.TabForward, () => this.area.PerformTextInput("\t"));
      Replace(EditingCommands.TabBackward, () => this.area.PerformTextInput("\t"));
      // Enter always ends a line as Windows does, whatever the rest of the text uses, with no indent.
      Replace(EditingCommands.EnterParagraphBreak, EnterLine);
      Replace(EditingCommands.EnterLineBreak, EnterLine);
      // AvalonEdit's Home stops at the indent, and its word keys at other places.
      Replace(EditingCommands.MoveToLineStart, () => MoveTo(RowStart(), false));
      Replace(EditingCommands.SelectToLineStart, () => MoveTo(RowStart(), true));
      Replace(EditingCommands.SelectToLineEnd, () => MoveTo(RowEndWithBreak(), true));
      Replace(EditingCommands.MoveRightByWord, () => MoveTo(TextBoxWords.Next(this.Text, MovingEnd()), false));
      Replace(EditingCommands.SelectRightByWord, () => MoveTo(TextBoxWords.Next(this.Text, MovingEnd()), true));
      Replace(EditingCommands.MoveLeftByWord, () => MoveTo(TextBoxWords.Previous(this.Text, MovingEnd()), false));
      Replace(EditingCommands.SelectLeftByWord, () => MoveTo(TextBoxWords.Previous(this.Text, MovingEnd()), true));
      Replace(EditingCommands.DeleteNextWord, () => DeleteWord(back: false));
      Replace(EditingCommands.DeletePreviousWord, () => DeleteWord(back: true));
      InBlock(EditingCommands.Delete, () => DeleteInBlock(back: false, word: false));
      InBlock(ApplicationCommands.Delete, () => DeleteInBlock(back: false, word: false));
      InBlock(EditingCommands.Backspace, () => DeleteInBlock(back: true, word: false));
      RemoveCodeEditorCommands();
    }

    // One new line; with a block at the end of it that moved, and its text stays.
    private void EnterLine() {
      EndBlock();
      Insert("\r\n");
    }

    // The length of the line end the selection ends with, or 0.
    private int SelectedLineEnd() {
      string selected = this.box.SelectedText;
      return selected.EndsWith("\r\n", StringComparison.Ordinal) ? 2
        : selected.EndsWith("\n", StringComparison.Ordinal) || selected.EndsWith("\r", StringComparison.Ordinal) ? 1 : 0;
    }

    // As a text box: typing over a selection that ends with a line end leaves that line end.
    private void TypeBeforeLineEnd(string value) {
      int start = this.box.SelectionStart, length = this.box.SelectionLength - SelectedLineEnd();
      UndoStack undo = this.box.Document.UndoStack;
      undo.StartUndoGroup();
      this.typing = true;
      using (this.box.Document.RunUpdate()) {
        this.box.Document.Replace(start, length, value);
        this.box.Select(start + value.Length, 0);
      }
      this.typing = false;
      this.typingRun = true;
      undo.EndUndoGroup();
      ScrollIntoView(start + value.Length);
    }

    // Our own action in place of AvalonEdit's for a command.
    private void Replace(RoutedCommand command, Action action) {
      CommandManager.AddPreviewExecutedHandler(this.area, (s, e) => {
        if (e.Command == command) {
          action();
          e.Handled = true;
        }
      });
    }

    // AvalonEdit has keys a text box doesn't, which would change the text of a note (Ctrl+D deletes a line, ...).
    private void RemoveCodeEditorCommands() {
      TextAreaInputHandler editing = this.area.DefaultInputHandler.Editing;
      foreach (CommandBinding binding in editing.CommandBindings.Where(b => IsCodeCommand(b.Command)).ToList()) {
        editing.CommandBindings.Remove(binding);
      }
      foreach (InputBinding binding in editing.InputBindings.Where(b => IsCodeCommand(b.Command)).ToList()) {
        editing.InputBindings.Remove(binding);
      }
    }

    private static bool IsCodeCommand(ICommand command) => CodeCommands.Contains(command);

    // Replaces the selection (or inserts at the caret) as an undo step of its own.
    private void Insert(string value) {
      if (Block != null) {
        if (value.IndexOfAny(LineEnds) < 0) {
          TypeInBlock(value, letters: false);
        } else {
          int end = ReplaceBlockAtTop(value);
          this.box.Select(end, 0);
          ScrollIntoView(end);
        }
        return;
      }
      int start = this.box.SelectionStart;
      this.typingRun = false;
      using (this.box.Document.RunUpdate()) {
        this.box.Document.Replace(start, this.box.SelectionLength, value);
        this.box.Select(start + value.Length, 0);
      }
      ScrollIntoView(start + value.Length);
    }

    private void DeleteWord(bool back) {
      if (Block != null) {
        DeleteInBlock(back, word: true);
      } else {
        DeleteTo(back ? TextBoxWords.Previous(this.Text, this.box.SelectionStart) : TextBoxWords.Next(this.Text, this.box.SelectionStart));
      }
    }

    private void DeleteTo(int other) {
      if (this.box.SelectionLength == 0) {
        int caret = this.box.SelectionStart;
        other = OverBar(other, caret);
        this.box.Select(Math.Min(caret, other), Math.Abs(other - caret));
      }
      if (this.box.SelectionLength > 0) {
        Insert("");
      }
    }

    // The end of the selection that moves with the keys (the caret).
    private int MovingEnd() => this.area.Caret.Offset;

    // Inside a bar the way goes on to its far side.
    private int OverBar(int index, int from) => index < from ? this.bars.BeforeBar(index) : this.bars.PastBar(index);

    private void MoveTo(int index, bool extend) {
      this.typingRun = false;
      index = OverBar(index, MovingEnd());
      if (extend) {
        int caret = MovingEnd();
        int start = this.box.SelectionStart, end = start + this.box.SelectionLength;
        int anchor = this.box.SelectionLength == 0 ? caret : caret == start ? end : start;
        this.area.Selection = Selection.Create(this.area, anchor, index);
      } else {
        this.area.ClearSelection();
      }
      this.area.Caret.Offset = index;
      this.area.Caret.DesiredXPos = double.NaN;
      ScrollIntoView(index);
    }

    private int RowStart() {
      int line = GetLineIndexFromCharacterIndex(MovingEnd());
      return line < 0 ? this.box.Document.GetLineByOffset(MovingEnd()).Offset : GetCharacterIndexFromLineIndex(line);
    }

    // Shift+End of a text box takes the line end too.
    private int RowEndWithBreak() {
      int line = GetLineIndexFromCharacterIndex(MovingEnd());
      return line < 0 ? this.box.Document.GetLineByOffset(MovingEnd()).EndOffset : GetCharacterIndexFromLineIndex(line) + GetLineLength(line);
    }

    // ---- Clipboard ----

    // Copy and Cut give just the text, as it is; Paste takes just plain text, as it is.
    private void UseTextBoxClipboard() {
      Replace(ApplicationCommands.Copy, () => CopySelection());
      Replace(ApplicationCommands.Cut, () => {
        if (CopySelection()) {
          Insert("");
        }
      });
      Replace(ApplicationCommands.Paste, Paste);
      CommandManager.AddPreviewCanExecuteHandler(this.area, (s, e) => {
        if (e.Command == ApplicationCommands.Paste) {
          IDataObject data = ClipboardData();
          e.CanExecute = PlainText(data) != null || HasPicture(data) || HasNoteText(data);
          e.Handled = true;
        }
      });
      // A drag gives what a copy gives; a drop of a note's text keeps its images.
      DataObject.AddCopyingHandler(this.area, (s, e) => {
        if (e.IsDragDrop && e.DataObject is DataObject data) {
          NoteClipboard.Fill(data, this.box.SelectedText, this.images.Lookup);
        }
      });
      // AvalonEdit's drag also gives HTML of the text as it is, tokens and all.
      DataObject.AddSettingDataHandler(this.area, (s, e) => {
        if (e.Format == DataFormats.Html && NoteImageText.HasImage(this.box.SelectedText)) {
          e.CancelCommand();
        }
      });
      DataObject.AddPastingHandler(this.area, (s, e) => {
        string text = NoteClipboard.Read(e.DataObject, KeepImage);
        if (text != null) {
          e.DataObject = new DataObject(DataFormats.UnicodeText, text);
        }
      });
    }

    private void KeepImage(byte[] png, int width, int height) {
      MDSHO.Data.DataStore.NoteImages.Add(png, width, height);
      this.images.ForgetMissing();
    }

    private static bool HasNoteText(IDataObject data) {
      try {
        return data != null && data.GetDataPresent(NoteClipboard.Format);
      } catch (ExternalException) {
        return false;
      }
    }

    private bool CopySelection() {
      if (this.area.Selection.IsEmpty) {
        return false;
      }
      string selected = this.SelectedText;
      DataObject data = NoteClipboard.Make(selected, this.images.Lookup);
      if (data == null) {
        data = new DataObject();
        data.SetData(DataFormats.UnicodeText, selected);
        data.SetData(DataFormats.Text, selected);
      }
      if (this.BlockRows > 1) {
        NoteClipboard.MarkAsBlock(data);
      }
      try {
        this.ClipboardTarget(data);
        return true;
      } catch (ExternalException) {
        // Another program holds the clipboard: nothing is copied, as in a text box.
        return false;
      }
    }

    // Plain text wins over a picture; text from other apps can't bring images in.
    private void Paste() {
      IDataObject data = ClipboardData();
      string copied = NoteClipboard.Read(data, KeepImage);
      if (copied != null) {
        if (copied.Length > 0) {
          PasteText(data, copied);
        }
        return;
      }
      string pasted = PlainText(data);
      if (pasted != null) {
        pasted = NoteImageText.Clean(pasted);
        if (pasted.Length > 0) {
          PasteText(data, pasted);
        }
        return;
      }
      PastePictures(data);
    }

    // A copied block goes in as a block, but not where lines wrap: a column is nothing there.
    private void PasteText(IDataObject data, string pasted) {
      if (!this.box.WordWrap && NoteClipboard.IsBlock(data)) {
        PasteBlock(NoteClipboard.RowsOf(data, pasted));
      } else {
        Insert(pasted);
      }
    }

    // What the clipboard holds; null when another program holds it.
    private IDataObject ClipboardData() {
      try {
        return this.ClipboardSource();
      } catch (ExternalException) {
        return null;
      }
    }

    // The plain text on the clipboard; null when it has none, or another program holds it.
    private static string PlainText(IDataObject data) {
      try {
        return data?.GetData(DataFormats.UnicodeText) as string ?? data?.GetData(DataFormats.Text) as string;
      } catch (ExternalException) {
        return null;
      }
    }

    // ---- Pictures ----

    private const string PngFormat = "PNG";
    private static readonly string[] PictureFiles = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

    private static bool HasPicture(IDataObject data) {
      try {
        return data != null && (data.GetDataPresent(PngFormat) || data.GetDataPresent(DataFormats.Bitmap) || PictureFilesOf(data).Length > 0);
      } catch (ExternalException) {
        return false;
      }
    }

    private static string[] PictureFilesOf(IDataObject data) {
      string[] files = data.GetDataPresent(DataFormats.FileDrop) ? data.GetData(DataFormats.FileDrop) as string[] : null;
      return (files ?? Array.Empty<string>())
        .Where(f => PictureFiles.Contains(System.IO.Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToArray();
    }

    // The pictures on the clipboard as PNG, in order; empty when there are none.
    private static System.Collections.Generic.List<NotePicture> Pictures(IDataObject data) {
      System.Collections.Generic.List<NotePicture> pictures = new System.Collections.Generic.List<NotePicture>();
      if (data == null) {
        return pictures;
      }
      object png = data.GetDataPresent(PngFormat) ? data.GetData(PngFormat) : null;
      byte[] bytes = png is System.IO.MemoryStream stream ? stream.ToArray() : png as byte[];
      if (bytes != null) {
        pictures.Add(NoteImagePictures.FromBytes(bytes));
      } else if (data.GetDataPresent(DataFormats.Bitmap) && data.GetData(DataFormats.Bitmap) is System.Windows.Media.Imaging.BitmapSource bitmap) {
        pictures.Add(NoteImagePictures.FromBitmap(bitmap));
      } else {
        foreach (string file in PictureFilesOf(data)) {
          pictures.Add(NoteImagePictures.FromBytes(System.IO.File.ReadAllBytes(file)));
        }
      }
      return pictures;
    }

    private void PastePictures(IDataObject data) {
      System.Collections.Generic.List<NotePicture> pictures;
      try {
        pictures = Pictures(data);
      } catch (Exception ex) when (ex is ExternalException || ex is NotSupportedException || ex is System.IO.IOException
          || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException) {
        MDSHO.Common.AppLog.Warning(ex, "A picture could not be pasted in a note");
        this.ImageRefused("The picture could not be read, so it was not pasted.");
        return;
      }
      if (pictures.Count == 0) {
        return;
      }
      NotePicture big = pictures.FirstOrDefault(p => p.Png.Length > NoteImageLimits.MaxImageBytes);
      if (big != null) {
        this.ImageRefused("The picture is too big to paste: " + Megabytes(big.Png.Length) + " as PNG. A picture can be at most "
          + Megabytes(NoteImageLimits.MaxImageBytes) + ".");
        return;
      }
      System.Collections.Generic.HashSet<string> had = new System.Collections.Generic.HashSet<string>(NoteImageText.Hashes(this.Text), StringComparer.Ordinal);
      long total = MDSHO.Data.DataStore.NoteImages.Bytes(had);
      foreach (NotePicture picture in pictures) {
        if (had.Add(NoteImageText.HashOf(picture.Png))) {
          total += picture.Png.Length;
        }
      }
      if (total > this.MaxNoteBytes) {
        this.ImageRefused("The note would hold more than " + Megabytes(NoteImageLimits.MaxNoteBytes)
          + " of pictures, so this one was not pasted. Remove some pictures from the note first.");
        return;
      }
      string tokens = string.Concat(pictures.Select(p => NoteImageText.Token(MDSHO.Data.DataStore.NoteImages.Add(p.Png, p.Width, p.Height))));
      this.images.ForgetMissing();
      Insert(tokens);
    }

    private static string Megabytes(long bytes) {
      double mb = bytes / (1024.0 * 1024.0);
      return (mb >= 10 ? Math.Round(mb).ToString(System.Globalization.CultureInfo.InvariantCulture)
        : Math.Round(mb, 1).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)) + " MB";
    }

    // ---- Mouse ----

    private void UseTextBoxMouse() {
      // A right-click outside the selection moves the caret there; the text menu then works on that place.
      this.box.PreviewMouseRightButtonUp += (s, e) => {
        if (OnScrollBar(e.OriginalSource as DependencyObject)) {
          return;
        }
        this.typingRun = false;
        Point at = e.GetPosition(this.box);
        int index = GetCharacterIndexFromPoint(at, false);
        if (Block != null ? !InBlock(at)
          : index < 0 || index < this.box.SelectionStart || index >= this.box.SelectionStart + this.box.SelectionLength) {
          this.area.Focus();
          Select(this.CaretAt(at), 0);
        }
      };
      this.box.PreviewMouseDown += (s, e) => this.typingRun = false;
      // A text box shows its selection only while it has the keyboard, or a menu of its own does.
      this.area.GotKeyboardFocus += (s, e) => {
        ShowSelection(true);
        UseCaret();
      };
      this.area.LostKeyboardFocus += (s, e) => ShowSelection(InMenu(e.NewFocus as DependencyObject));
    }

    private static bool InMenu(DependencyObject focus) {
      for (DependencyObject d = focus; d != null; d = Parent(d)) {
        if (d is ContextMenu || d is Menu) {
          return true;
        }
      }
      return false;
    }

    private bool selectionShown;

    private void ShowSelection(bool show) {
      this.selectionShown = show;
      UseSelectionColors();
    }

    // ---- Look ----

    // As a text box: no caret beside a selection.
    private void UseCaret() {
      if (!this.area.IsKeyboardFocused) {
        return;
      }
      if (HasSelection) {
        this.area.Caret.Hide();
      } else {
        RestartBlink();
        this.area.Caret.Show();
      }
    }

    // AvalonEdit restarts its blink when the caret shows, but a tick already due still runs and puts the new caret
    // out for a whole blink. Stopping the timer drops that tick.
    private void RestartBlink() {
      if (this.blinkTimer != null && this.blinkTimer.IsEnabled) {
        this.blinkTimer.Stop();
        this.blinkTimer.Start();
      }
    }

    // AvalonEdit keeps the timer private.
    private static System.Windows.Threading.DispatcherTimer BlinkTimer(TextArea area) {
      object layer = typeof(Caret).GetField("caretAdorner", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(area.Caret);
      return layer?.GetType().GetField("caretBlinkTimer", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(layer) as System.Windows.Threading.DispatcherTimer;
    }

    // The caret has the text colour. The selection looks like a text box's, which lays a see-through highlight over the
    // text: so it is the highlight under the text, and the text itself mixed with it.
    private void UseColors() {
      this.selectionColorsDue = false;
      this.area.Caret.CaretBrush = this.box.Foreground;
      // Drawing gets slower with every use of a brush that can still change, as when many bars part the text.
      this.view.SetValue(Control.ForegroundProperty, (Brush)this.box.Foreground?.GetCurrentValueAsFrozen());
      if (!this.selectionShown) {
        this.area.SelectionBrush = Brushes.Transparent;
        this.area.SelectionForeground = null;
        Redraw();
        return;
      }
      Color highlight = SystemColors.HighlightColor;
      this.area.SelectionBrush = Frozen(new SolidColorBrush(highlight) { Opacity = SelectionOpacity });
      Color words = (this.box.Foreground as SolidColorBrush)?.Color ?? Colors.Black;
      byte Mix(byte under, byte over) => (byte)Math.Round(under * (1 - SelectionOpacity) + over * SelectionOpacity);
      this.area.SelectionForeground = Frozen(new SolidColorBrush(Color.FromArgb(words.A, Mix(words.R, highlight.R), Mix(words.G, highlight.G), Mix(words.B, highlight.B))));
      Redraw();
    }

    // AvalonEdit lays out the whole view (and its pictures) again when the selection's colours change. Without a
    // selection they don't show: then they wait until there is one, so getting or losing the keyboard doesn't lag.
    private bool selectionColorsDue;

    // A block of no width shows too, as a line on each of its rows.
    private bool HasSelection => !this.area.Selection.IsEmpty || Block != null;

    private void UseSelectionColors() {
      if (!HasSelection) {
        this.selectionColorsDue = true;
        return;
      }
      UseColors();
    }

    private void Redraw() {
      this.view.Redraw();
      this.view.InvalidateLayer(KnownLayer.Background);
      this.frames.InvalidateVisual();
    }

    private static Brush Frozen(Brush brush) {
      brush.Freeze();
      return brush;
    }

    public FontFamily FontFamily {
      get => this.box.FontFamily;
      set => this.box.FontFamily = value;
    }

    public double FontSize {
      get => this.box.FontSize;
      set => this.box.FontSize = value;
    }

    public Typeface Typeface => new Typeface(this.box.FontFamily, this.box.FontStyle, this.box.FontWeight, this.box.FontStretch);

    public bool WrapText {
      get => this.box.WordWrap;
      set {
        if (value) {
          EndBlock();
        }
        this.box.WordWrap = value;
        this.box.HorizontalScrollBarVisibility = value ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
      }
    }

    public Thickness Padding => this.box.Padding;

    public double RoomAfterText { set => this.box.View.RoomAfterText = value; }

    public ScrollBarVisibility HorizontalScrollBarVisibility => this.box.HorizontalScrollBarVisibility;

    public ScrollBarVisibility VerticalScrollBarVisibility => this.box.VerticalScrollBarVisibility;

    public Brush Background => this.box.Background;

    public Brush Foreground => this.box.Foreground;

    public Brush CaretBrush => this.area.Caret.CaretBrush;

    public void SetBackground(Brush background) => this.box.Background = background;

    public void BindColors(BindingBase background, BindingBase words) {
      this.box.SetBinding(Control.BackgroundProperty, background);
      this.box.SetBinding(Control.ForegroundProperty, words);
      UseColors();
    }

    public void UseThemeColors(object backgroundKey, object textKey) {
      this.box.SetResourceReference(Control.BackgroundProperty, backgroundKey);
      this.box.SetResourceReference(Control.ForegroundProperty, textKey);
      UseColors();
    }

    public event EventHandler LayoutChanged;

    public event EventHandler ColorsChanged;

    // ---- Lines ----

    // The text view can tell places once it has a size; its lines are then laid out if a change is still waiting.
    private bool Ready() {
      if (this.view.ActualWidth <= 0) {
        return false;
      }
      this.box.View.UseTextBoxTabs();
      if (!this.view.VisualLinesValid) {
        this.box.UpdateLayout();
        this.view.EnsureVisualLines();
      }
      return this.view.VisualLinesValid;
    }

    private VisualLine Layout(DocumentLine line) {
      this.box.View.UseTextBoxTabs();
      VisualLine visual = this.view.GetOrConstructVisualLine(line);
      this.rows.Know(visual);
      return visual;
    }

    public int LineCount => Ready() ? this.rows.Count() : -1;

    public int GetFirstVisibleLineIndex() {
      if (!Ready()) {
        return -1;
      }
      double top = this.view.ScrollOffset.Y;
      foreach (VisualLine line in this.view.VisualLines) {
        this.rows.Know(line);
        AvalonLineRows places = AvalonLineRows.Of(line);
        for (int row = places.RowAt(top); row < places.Count; row++) {
          if (places.Bottom(row) > top + 0.01) {
            return this.rows.FirstRowOf(line.FirstDocumentLine.LineNumber) + row;
          }
        }
      }
      return -1;
    }

    public int GetLastVisibleLineIndex() {
      if (!Ready()) {
        return -1;
      }
      double bottom = this.view.ScrollOffset.Y + this.view.ActualHeight;
      foreach (VisualLine line in this.view.VisualLines.Reverse()) {
        this.rows.Know(line);
        AvalonLineRows places = AvalonLineRows.Of(line);
        for (int row = places.RowAt(bottom); row >= 0; row--) {
          if (places.Top(row) < bottom - 0.01) {
            return this.rows.FirstRowOf(line.FirstDocumentLine.LineNumber) + row;
          }
        }
      }
      return -1;
    }

    public int GetLineIndexFromCharacterIndex(int index) {
      if (!Ready() || index < 0 || index > this.box.Document.TextLength) {
        return -1;
      }
      DocumentLine line = this.box.Document.GetLineByOffset(index);
      if (!this.box.WordWrap) {
        return line.LineNumber - 1;
      }
      VisualLine visual = Layout(line);
      int row = AvalonLineRows.Of(visual).RowOfColumn(visual.GetVisualColumn(Math.Min(index - line.Offset, line.Length)));
      return this.rows.FirstRowOf(line.LineNumber) + row;
    }

    public int GetCharacterIndexFromLineIndex(int row) {
      if (!Ready() || !(this.rows.Find(row) is (DocumentLine line, int at))) {
        return -1;
      }
      return at == 0 ? line.Offset : line.Offset + AvalonLineRows.Of(Layout(line)).FirstOffset(at);
    }

    public int GetLineLength(int row) {
      if (!Ready() || !(this.rows.Find(row) is (DocumentLine line, int at))) {
        return 0;
      }
      if (!this.box.WordWrap) {
        return line.TotalLength;
      }
      AvalonLineRows places = AvalonLineRows.Of(Layout(line));
      return (at < places.Count - 1 ? places.FirstOffset(at + 1) : line.TotalLength) - places.FirstOffset(at);
    }

    // ---- Places ----

    public Rect GetRectFromCharacterIndex(int index, bool trailingEdge = false) {
      if (!Ready() || index < 0 || index > this.box.Document.TextLength) {
        return Rect.Empty;
      }
      Rect inView = InDocument(index, trailingEdge);
      inView.Offset(-this.view.ScrollOffset.X, -this.view.ScrollOffset.Y);
      return new Rect(this.view.TranslatePoint(inView.TopLeft, this.box), new Size(0, inView.Height));
    }

    // The edge of a character, from the top left of the whole text.
    private Rect InDocument(int index, bool trailingEdge) {
      DocumentLine line = this.box.Document.GetLineByOffset(index);
      VisualLine visual = Layout(line);
      int relative = Math.Min(index - line.Offset, line.Length);
      int column = visual.GetVisualColumn(relative);
      AvalonLineRows places = AvalonLineRows.Of(visual);
      int number = places.RowOfColumn(column);
      TextLine row = visual.TextLines[number];
      double x = visual.GetTextLineVisualXPosition(row, column);
      if (trailingEdge && relative < line.Length) {
        int next = relative + 1;
        if (next < line.Length && char.IsLowSurrogate(this.box.Document.GetCharAt(line.Offset + next))) {
          next++;
        }
        next = Math.Min(line.Length, this.bars.PastBar(line.Offset + next) - line.Offset);
        double right = visual.GetTextLineVisualXPosition(row, visual.GetVisualColumn(next));
        // A space that ends a wrapped row has no width there; it is given its own.
        x = right - x < 0.5 && this.box.Document.GetCharAt(index) == ' ' ? x + SpaceWidth() : right;
      }
      return new Rect(x, places.Top(number), 0, row.Height);
    }

    private double SpaceWidth() {
      return new FormattedText(" ", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, this.Typeface,
        this.box.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(this.view).PixelsPerDip).WidthIncludingTrailingWhitespace;
    }

    public int GetCharacterIndexFromPoint(Point at, bool snapToText) {
      if (!Ready()) {
        return -1;
      }
      Point p = this.box.TranslatePoint(at, this.view);
      p.Offset(this.view.ScrollOffset.X, this.view.ScrollOffset.Y);
      VisualLine visual = this.view.GetVisualLineFromVisualTop(p.Y);
      if (visual == null) {
        if (!snapToText || this.view.VisualLines.Count == 0) {
          return -1;
        }
        visual = p.Y < this.view.VisualLines[0].VisualTop ? this.view.VisualLines[0] : this.view.VisualLines[this.view.VisualLines.Count - 1];
      }
      AvalonLineRows places = AvalonLineRows.Of(visual);
      int number = places.RowAt(p.Y);
      TextLine row = visual.TextLines[number];
      int first = places.FirstColumn(number);
      // The row's last place: the next row's first, or the end of the line's text.
      int end = number < places.Count - 1 ? places.FirstColumn(number + 1) : visual.VisualLength;
      double left = visual.GetTextLineVisualXPosition(row, first);
      double right = end > first ? visual.GetTextLineVisualXPosition(row, end) : left;
      if (!snapToText && (p.X < left || p.X >= right || p.Y < visual.VisualTop || p.Y >= visual.VisualTop + visual.Height)) {
        return -1;
      }
      int column = first;
      while (column < end - 1 && visual.GetTextLineVisualXPosition(row, column + 1) <= p.X) {
        column++;
      }
      return visual.FirstDocumentLine.Offset + visual.GetRelativeOffset(column);
    }

    public Rect TextAreaIn(UIElement target) {
      ScrollContentPresenter presenter = Descendant<ScrollContentPresenter>(this.box);
      if (presenter == null || presenter.ActualWidth <= 0) {
        return new Rect(target.RenderSize);
      }
      // Without the room kept for the hidden scroll bar: a click there is a click in the padding.
      Size size = new Size(Math.Max(0, presenter.ActualWidth - Gutter), presenter.ActualHeight);
      return presenter.TransformToVisual(target).TransformBounds(new Rect(size));
    }

    private double Gutter => this.view is NoteTextView text ? text.GutterWidth : 0;

    public double RightEdgeIn(UIElement target) {
      ScrollBar bar = Descendant<ScrollBar>(this.box, b => b.Orientation == Orientation.Vertical && b.IsVisible && b.ActualWidth > 0);
      return bar != null ? bar.TranslatePoint(new Point(0, 0), target).X : this.box.TranslatePoint(new Point(this.box.ActualWidth, 0), target).X;
    }

    // Off the text view, AvalonEdit ignores clicks.
    public bool InPadding(Point at) {
      return new Rect(this.box.RenderSize).Contains(at)
        && !(this.view.ActualWidth > 0 && new Rect(0, 0, Math.Max(0, this.view.ActualWidth - Gutter), this.view.ActualHeight).Contains(this.box.TranslatePoint(at, this.view)));
    }

    // As AvalonEdit does after a click right of a wrapped row.
    public void ShowCaretAtRowEnd() {
      if (this.box.SelectionLength > 0 || !Ready()) {
        return;
      }
      int offset = this.area.Caret.Offset;
      DocumentLine line = this.box.Document.GetLineByOffset(offset);
      if (offset == line.Offset) {
        return;
      }
      VisualLine visual = Layout(line);
      int column = visual.GetVisualColumn(offset - line.Offset);
      AvalonLineRows places = AvalonLineRows.Of(visual);
      int row = places.RowOfColumn(column);
      if (row == 0 || places.FirstColumn(row) != column) {
        return;
      }
      this.area.Caret.Position = new TextViewPosition(this.box.Document.GetLocation(offset), column) { IsAtEndOfLine = true };
      this.area.Caret.DesiredXPos = double.NaN;
    }

    public bool OnScrollBar(DependencyObject source) {
      for (DependencyObject d = source; d != null && d != this.box; d = Parent(d)) {
        if (d is ScrollBar) {
          return true;
        }
      }
      return false;
    }

    // ---- Scrolling ----

    public double VerticalOffset => this.box.VerticalOffset;

    public double HorizontalOffset => this.box.HorizontalOffset;

    public void ScrollToVerticalOffset(double offset) => this.box.ScrollToVerticalOffset(offset);

    public void ScrollToHorizontalOffset(double offset) => this.box.ScrollToHorizontalOffset(offset);

    public void ScrollToLine(int row) {
      int index = GetCharacterIndexFromLineIndex(row);
      if (index >= 0) {
        ScrollIntoView(index);
      }
    }

    public void ScrollToHome() => this.box.ScrollToHome();

    public void ScrollToEnd() {
      this.box.ScrollToEnd();
      if (!this.box.IsLoaded) {
        return;
      }
      // The height of lines not laid out yet is a guess: once they show, the end may have moved.
      this.box.UpdateLayout();
      this.box.ScrollToEnd();
      this.box.UpdateLayout();
      this.shown = (this.box.Document.TextLength, this.view.ScrollOffset);
    }

    // What shows the place last scrolled to again, for when the heights worked out next move it; null after the view
    // was moved on from there.
    private Action HoldShown() {
      if (this.shown is (int index, Vector offset) && (this.view.ScrollOffset - offset).Length < 0.5) {
        return () => ScrollIntoView(index);
      }
      return null;
    }

    // As little as needed to show a place, as a text box scrolls to its caret.
    private void ScrollIntoView(int index) {
      ScrollIntoView(index, () => InDocument(Math.Min(index, this.box.Document.TextLength), false));
    }

    // The same for a place that can be right of its line's end; index is the nearest one in the text.
    private void ScrollIntoView(int index, Func<Rect> place) {
      if (!this.box.IsLoaded || !Ready()) {
        return;
      }
      // Twice, since laying out lines for the first time can move the place.
      for (int pass = 0; pass < 3; pass++) {
        Rect at = place();
        Vector now = this.view.ScrollOffset;
        double top = at.Top < now.Y ? at.Top : at.Bottom > now.Y + this.view.ActualHeight ? at.Bottom - this.view.ActualHeight : now.Y;
        double left = this.box.WordWrap ? 0
          : at.X < now.X ? at.X : at.X + 1 > now.X + this.view.ActualWidth ? at.X + 1 - this.view.ActualWidth : now.X;
        if (Math.Abs(top - now.Y) < 0.01 && Math.Abs(left - now.X) < 0.01) {
          break;
        }
        this.box.ScrollToVerticalOffset(top);
        this.box.ScrollToHorizontalOffset(left);
        this.box.UpdateLayout();
        if (!Ready()) {
          return;
        }
      }
      this.shown = (index, this.view.ScrollOffset);
    }

    public void ScrollToward(Point at) {
      Rect shown = TextAreaIn(this.box);
      if (at.Y < shown.Top) {
        this.box.LineUp();
      } else if (at.Y > shown.Bottom) {
        this.box.LineDown();
      }
      if (at.X < shown.Left) {
        this.box.ScrollToHorizontalOffset(Math.Max(0, this.box.HorizontalOffset - SidewaysStep));
      } else if (at.X > shown.Right) {
        this.box.ScrollToHorizontalOffset(this.box.HorizontalOffset + SidewaysStep);
      }
      this.box.UpdateLayout();
    }

    public event EventHandler ViewChanged;

    private static DependencyObject Parent(DependencyObject d) {
      return d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
    }

    private ScrollBar verticalBar;
    private double pictureRoom = double.NaN;

    // Pictures fit the text's width with the vertical scroll bar shown, whether it shows or not. Fitting the width
    // without it made a picture shorter when the bar came, so the bar went again, and the note laid out without end.
    private double PictureRoom() {
      this.verticalBar ??= Descendant<ScrollBar>(this.box, b => b.Orientation == Orientation.Vertical);
      if (this.verticalBar == null) {
        return this.view.ActualWidth;
      }
      // The bar's room as last laid out (none while hidden), and as it is when shown; both with its margin.
      double sides = this.verticalBar.Margin.Left + this.verticalBar.Margin.Right;
      double now = this.verticalBar.ActualWidth > 0 ? this.verticalBar.ActualWidth + sides : 0;
      double shown = (double.IsNaN(this.verticalBar.Width) ? SystemParameters.VerticalScrollBarWidth : this.verticalBar.Width) + sides;
      return this.view.ActualWidth + now - shown;
    }

    private static T Descendant<T>(DependencyObject root, Func<T, bool> match = null) where T : DependencyObject {
      for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
        DependencyObject child = VisualTreeHelper.GetChild(root, i);
        T found = child is T t && (match == null || match(t)) ? t : Descendant(child, match);
        if (found != null) {
          return found;
        }
      }
      return null;
    }
  }
}
