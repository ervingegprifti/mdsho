using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace MDSHO.Editors {

  /// <summary>
  /// What a text window and its helpers need from the control that edits the text, so a Note window can use another one.
  /// Characters are counted in <see cref="Text"/>, line ends included. A line is a row on screen: with
  /// <see cref="WrapText"/> a paragraph can be several. Points and rectangles are in the coordinates of
  /// <see cref="Element"/>.
  /// </summary>
  public interface INoteEditor {
    /// <summary>The control in the window: its mouse events, text menu, name and size.</summary>
    FrameworkElement Element { get; }

    /// <summary>The part that takes the keyboard: the target of keys and of Cut, Copy and Paste.</summary>
    UIElement InputElement { get; }

    // ---- Text, caret and selection ----

    /// <summary>The whole text, with its line ends as they are. Never null.</summary>
    string Text { get; set; }

    int CaretIndex { get; set; }

    int SelectionStart { get; }

    int SelectionLength { get; }

    /// <summary>The selected text. Setting it replaces the selection and leaves the new text selected.</summary>
    string SelectedText { get; set; }

    void Select(int start, int length);

    void SelectAll();

    /// <summary>
    /// How many lines the block (vertical) selection is over; 0 for an ordinary one. With a block,
    /// <see cref="SelectedText"/> is only the text in the block, one line for each of its lines, while
    /// <see cref="SelectionStart"/> and <see cref="SelectionLength"/> go from its first character to its last.
    /// </summary>
    int BlockRows { get; }

    /// <summary>Ends a block selection, with the caret at the end of the block that moved. Does nothing without one.</summary>
    void EndBlock();

    /// <summary>Puts the text of the block again right of it and selects the copy; false when there is no text in a block.</summary>
    bool DuplicateBlock();

    /// <summary>The caret moved or the selection changed.</summary>
    event EventHandler SelectionChanged;

    /// <summary>The text changed, by typing or by setting it.</summary>
    event EventHandler<EditorTextChangedEventArgs> TextChanged;

    /// <summary>The parts of the text covered by a bar (redacted words) in the lines from one place to another, in order.</summary>
    IReadOnlyList<(int Start, int Length)> Covered(int first, int end);

    // ---- Undo ----

    bool CanUndo { get; }

    bool CanRedo { get; }

    bool Undo();

    bool Redo();

    // ---- Focus and keys ----

    bool Focus();

    bool IsKeyboardFocused { get; }

    /// <summary>True when Tab types a tab (and pasted tabs stay tabs); Ctrl+Tab then moves the focus.</summary>
    bool TabTypesTab { get; }

    // ---- Look ----

    FontFamily FontFamily { get; set; }

    /// <summary>The text size in DIPs.</summary>
    double FontSize { get; set; }

    /// <summary>The font the text is drawn in.</summary>
    Typeface Typeface { get; }

    /// <summary>True while the text wraps at the editor's edge (no sideways scrolling then).</summary>
    bool WrapText { get; set; }

    Thickness Padding { get; }

    /// <summary>When the sideways scroll bar shows: never while the text wraps, else only when needed.</summary>
    ScrollBarVisibility HorizontalScrollBarVisibility { get; }

    ScrollBarVisibility VerticalScrollBarVisibility { get; }

    Brush Background { get; }

    Brush Foreground { get; }

    Brush CaretBrush { get; }

    /// <summary>Extra room to scroll to past the end of the longest line, for what is drawn there (the paragraph marks).</summary>
    double RoomAfterText { set; }

    /// <summary>Gives the editor a background, until other colours are bound or taken from the theme.</summary>
    void SetBackground(Brush background);

    /// <summary>The background and the text (with the caret) follow two bindings.</summary>
    void BindColors(BindingBase background, BindingBase text);

    /// <summary>The background and the text (with the caret) follow two theme resources.</summary>
    void UseThemeColors(object backgroundKey, object textKey);

    /// <summary>The font, text size or wrapping changed.</summary>
    event EventHandler LayoutChanged;

    /// <summary>The background or the text colour changed.</summary>
    event EventHandler ColorsChanged;

    // ---- Lines ----

    int LineCount { get; }

    /// <summary>The first line on screen, or -1 when not known yet.</summary>
    int GetFirstVisibleLineIndex();

    int GetLastVisibleLineIndex();

    int GetLineIndexFromCharacterIndex(int index);

    int GetCharacterIndexFromLineIndex(int line);

    /// <summary>The characters of a line, its line end included.</summary>
    int GetLineLength(int line);

    // ---- Places ----

    /// <summary>The leading (or trailing) edge of a character, as high as its line; empty when not known.</summary>
    Rect GetRectFromCharacterIndex(int index, bool trailingEdge = false);

    /// <summary>The character at a point (the nearest one with <paramref name="snapToText"/>), or -1.</summary>
    int GetCharacterIndexFromPoint(Point at, bool snapToText);

    /// <summary>The part that shows text, inside the padding and the scroll bars, in the coordinates of <paramref name="target"/>.</summary>
    Rect TextAreaIn(UIElement target);

    /// <summary>The right edge of the editor, or the left of its vertical scroll bar when one shows, in the coordinates of <paramref name="target"/>.</summary>
    double RightEdgeIn(UIElement target);

    /// <summary>True when a point is in the editor but off its text, where the control itself ignores clicks.</summary>
    bool InPadding(Point at);

    /// <summary>True when <paramref name="source"/> (what the mouse is on) is part of a scroll bar of the editor.</summary>
    bool OnScrollBar(DependencyObject source);

    /// <summary>
    /// Where a wrapped row ends and the next begins is one place in the text: a caret there shows at the end of the row
    /// above, as after a click right of that row. Does nothing elsewhere, or when the editor decides this itself.
    /// </summary>
    void ShowCaretAtRowEnd();

    // ---- Links ----

    /// <summary>The web address at a character, or "" when there is none or a part of it is redacted.</summary>
    string LinkAt(int index);

    /// <summary>A link was clicked with Ctrl held: its address.</summary>
    event Action<string> LinkClicked;

    // ---- Scrolling ----

    double VerticalOffset { get; }

    double HorizontalOffset { get; }

    void ScrollToVerticalOffset(double offset);

    void ScrollToHorizontalOffset(double offset);

    void ScrollToLine(int line);

    void ScrollToHome();

    void ScrollToEnd();

    /// <summary>Scrolls one step toward a point outside the text area (as a drag does), and updates the layout.</summary>
    void ScrollToward(Point at);

    /// <summary>The text scrolled or the editor changed its size.</summary>
    event EventHandler ViewChanged;
  }

  /// <summary>One change of the text.</summary>
  public sealed class EditorTextChangedEventArgs : EventArgs {
    public EditorTextChangedEventArgs(int removedLength) {
      this.RemovedLength = removedLength;
    }

    /// <summary>How many characters the change took out.</summary>
    public int RemovedLength { get; }
  }
}
