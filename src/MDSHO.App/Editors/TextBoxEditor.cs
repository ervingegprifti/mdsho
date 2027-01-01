using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace MDSHO.Editors {

  /// <summary>An <see cref="INoteEditor"/> over a plain WPF text box.</summary>
  public sealed class TextBoxEditor : INoteEditor {
    private readonly TextBox box;

    public TextBoxEditor(TextBox box) {
      this.box = box ?? throw new ArgumentNullException(nameof(box));
      box.SelectionChanged += (s, e) => this.SelectionChanged?.Invoke(this, EventArgs.Empty);
      box.TextChanged += (s, e) => this.TextChanged?.Invoke(this, new EditorTextChangedEventArgs(e.Changes.Sum(c => c.RemovedLength)));
      box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => this.ViewChanged?.Invoke(this, EventArgs.Empty)));
      box.SizeChanged += (s, e) => this.ViewChanged?.Invoke(this, EventArgs.Empty);
      Watch((s, e) => this.LayoutChanged?.Invoke(this, EventArgs.Empty),
        Control.FontSizeProperty, Control.FontFamilyProperty, Control.FontWeightProperty, TextBox.TextWrappingProperty);
      Watch((s, e) => this.ColorsChanged?.Invoke(this, EventArgs.Empty), Control.ForegroundProperty, Control.BackgroundProperty);
    }

    // Removed when the window closes, since the descriptors would keep the text box alive.
    private void Watch(EventHandler changed, params DependencyProperty[] properties) {
      foreach (DependencyProperty property in properties) {
        DependencyPropertyDescriptor descriptor = DependencyPropertyDescriptor.FromProperty(property, typeof(TextBox));
        descriptor.AddValueChanged(this.box, changed);
        this.box.Unloaded += (s, e) => descriptor.RemoveValueChanged(this.box, changed);
      }
    }

    public FrameworkElement Element => this.box;

    public UIElement InputElement => this.box;

    // ---- Text, caret and selection ----

    public string Text {
      get => this.box.Text ?? "";
      set => this.box.Text = value;
    }

    public int CaretIndex {
      get => this.box.CaretIndex;
      set => this.box.CaretIndex = value;
    }

    public int SelectionStart => this.box.SelectionStart;

    public int SelectionLength => this.box.SelectionLength;

    public string SelectedText {
      get => this.box.SelectedText;
      set => this.box.SelectedText = value;
    }

    public void Select(int start, int length) => this.box.Select(start, length);

    public void SelectAll() => this.box.SelectAll();

    // Only a note has block selections.
    public int BlockRows => 0;

    public void EndBlock() { }

    public bool DuplicateBlock() => false;

    // A text box can't show a part of its text in another way, so comments and snippets have no links.
    public string LinkAt(int index) => "";

    public event Action<string> LinkClicked {
      add { }
      remove { }
    }

    public event EventHandler SelectionChanged;

    public event EventHandler<EditorTextChangedEventArgs> TextChanged;

    // ---- Undo, focus and keys ----

    public bool CanUndo => this.box.CanUndo;

    public bool CanRedo => this.box.CanRedo;

    public bool Undo() => this.box.Undo();

    public bool Redo() => this.box.Redo();

    public bool Focus() => this.box.Focus();

    public bool IsKeyboardFocused => this.box.IsKeyboardFocused;

    public bool TabTypesTab => this.box.AcceptsTab;

    // ---- Look ----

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
      get => this.box.TextWrapping == TextWrapping.Wrap;
      set {
        this.box.TextWrapping = value ? TextWrapping.Wrap : TextWrapping.NoWrap;
        this.box.HorizontalScrollBarVisibility = value ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
      }
    }

    public Thickness Padding => this.box.Padding;

    // Only a note draws after its text.
    public double RoomAfterText { set { } }

    public ScrollBarVisibility HorizontalScrollBarVisibility => this.box.HorizontalScrollBarVisibility;

    public ScrollBarVisibility VerticalScrollBarVisibility => this.box.VerticalScrollBarVisibility;

    public Brush Background => this.box.Background;

    public Brush Foreground => this.box.Foreground;

    public Brush CaretBrush => this.box.CaretBrush;

    public void SetBackground(Brush background) => this.box.Background = background;

    public void BindColors(BindingBase background, BindingBase text) {
      this.box.SetBinding(Control.BackgroundProperty, background);
      this.box.SetBinding(Control.ForegroundProperty, text);
      this.box.SetBinding(TextBoxBase.CaretBrushProperty, text);
    }

    public void UseThemeColors(object backgroundKey, object textKey) {
      this.box.SetResourceReference(Control.BackgroundProperty, backgroundKey);
      this.box.SetResourceReference(Control.ForegroundProperty, textKey);
      this.box.SetResourceReference(TextBoxBase.CaretBrushProperty, textKey);
    }

    public event EventHandler LayoutChanged;

    // Only a note has redacted words.
    public System.Collections.Generic.IReadOnlyList<(int Start, int Length)> Covered(int first, int end) => Array.Empty<(int, int)>();

    public event EventHandler ColorsChanged;

    // ---- Lines and places ----

    public int LineCount => this.box.LineCount;

    public int GetFirstVisibleLineIndex() => this.box.GetFirstVisibleLineIndex();

    public int GetLastVisibleLineIndex() => this.box.GetLastVisibleLineIndex();

    public int GetLineIndexFromCharacterIndex(int index) => this.box.GetLineIndexFromCharacterIndex(index);

    public int GetCharacterIndexFromLineIndex(int line) => this.box.GetCharacterIndexFromLineIndex(line);

    public int GetLineLength(int line) => this.box.GetLineLength(line);

    public Rect GetRectFromCharacterIndex(int index, bool trailingEdge = false) => this.box.GetRectFromCharacterIndex(index, trailingEdge);

    public int GetCharacterIndexFromPoint(Point at, bool snapToText) => this.box.GetCharacterIndexFromPoint(at, snapToText);

    public Rect TextAreaIn(UIElement target) {
      ScrollContentPresenter presenter = Descendant<ScrollContentPresenter>(this.box);
      if (presenter == null || presenter.ActualWidth <= 0) {
        return new Rect(target.RenderSize);
      }
      return presenter.TransformToVisual(target).TransformBounds(new Rect(presenter.RenderSize));
    }

    public double RightEdgeIn(UIElement target) {
      ScrollBar bar = Descendant<ScrollBar>(this.box, b => b.Orientation == Orientation.Vertical && b.IsVisible && b.ActualWidth > 0);
      return bar != null ? bar.TranslatePoint(new Point(0, 0), target).X : this.box.TranslatePoint(new Point(this.box.ActualWidth, 0), target).X;
    }

    public bool InPadding(Point at) => new Rect(this.box.RenderSize).Contains(at) && !OnTextView(at);

    // A text box places its caret itself.
    public void ShowCaretAtRowEnd() { }

    // On the element that shows the text, where the text box places the caret itself; elsewhere it ignores the click.
    private bool OnTextView(Point at) {
      ScrollContentPresenter presenter = Descendant<ScrollContentPresenter>(this.box);
      FrameworkElement view = presenter != null && VisualTreeHelper.GetChildrenCount(presenter) > 0 ? VisualTreeHelper.GetChild(presenter, 0) as FrameworkElement : null;
      if (view == null) {
        return true;
      }
      return new Rect(view.RenderSize).Contains(this.box.TranslatePoint(at, view));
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

    public void ScrollToLine(int line) => this.box.ScrollToLine(line);

    public void ScrollToHome() => this.box.ScrollToHome();

    public void ScrollToEnd() => this.box.ScrollToEnd();

    public void ScrollToward(Point at) {
      Rect area = TextAreaIn(this.box);
      if (at.Y < area.Top) {
        this.box.LineUp();
      } else if (at.Y > area.Bottom) {
        this.box.LineDown();
      }
      if (at.X < area.Left) {
        this.box.LineLeft();
      } else if (at.X > area.Right) {
        this.box.LineRight();
      }
      this.box.UpdateLayout();
    }

    public event EventHandler ViewChanged;

    private static DependencyObject Parent(DependencyObject d) {
      return d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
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
