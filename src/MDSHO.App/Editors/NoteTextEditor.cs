using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace MDSHO.Editors {

  /// <summary>
  /// AvalonEdit's editor with a text view of our own, which has a text box's tab stops. AvalonEdit sets them in whole
  /// spaces; a text box has one every 4 em, so that width goes in as the space width the tab stops are made from.
  /// </summary>
  internal sealed class NoteTextEditor : TextEditor {
    public NoteTextEditor() : this(new NoteTextView()) { }

    private NoteTextEditor(NoteTextView view) : base(new NoteTextArea(view)) {
      this.View = view;
    }

    public NoteTextView View { get; }

    private sealed class NoteTextArea : TextArea {
      public NoteTextArea(TextView view) : base(view) { }
    }
  }

  internal sealed class NoteTextView : TextView {
    private static readonly FieldInfo SpaceWidthField = typeof(TextView).GetField("wideSpaceWidth", BindingFlags.Instance | BindingFlags.NonPublic);
    // AvalonEdit has no setting for the width it scrolls over.
    private static readonly MethodInfo SetScrollDataMethod = typeof(TextView).GetMethod("SetScrollData", BindingFlags.Instance | BindingFlags.NonPublic);
    private double roomAfterText;
    // The width the lines were last laid out for.
    private double laidOutWidth = double.NaN;

    /// <summary>Extra width to scroll over past the longest line, while the text doesn't wrap.</summary>
    public double RoomAfterText {
      set {
        if (this.roomAfterText != value) {
          this.roomAfterText = value;
          InvalidateMeasure();
        }
      }
    }

    /// <summary>To be called before lines are laid out; AvalonEdit measures its own width anew after a font change.</summary>
    public void UseTextBoxTabs() {
      // Reading a metric first makes AvalonEdit measure its own, which would else replace ours later.
      _ = this.DefaultLineHeight;
      SpaceWidthField?.SetValue(this, 4 * (double)GetValue(System.Windows.Documents.TextElement.FontSizeProperty));
    }

    protected override Size MeasureOverride(Size availableSize) {
      UseTextBoxTabs();
      IScrollInfo scroll = this;
      if (ScrollBarComesBack(availableSize)) {
        // Still too tall: the scroll viewer measures again at once, with its bar and the width the lines have.
        SetScrollDataMethod.Invoke(this, new object[] { availableSize, new Size(scroll.ExtentWidth, scroll.ExtentHeight), this.ScrollOffset });
        return new Size(Math.Min(availableSize.Width, this.DesiredSize.Width), availableSize.Height);
      }
      Size size = base.MeasureOverride(availableSize);
      this.laidOutWidth = availableSize.Width;
      if (this.roomAfterText <= 0 || !scroll.CanHorizontallyScroll) {
        return size;
      }
      Size viewport = new Size(scroll.ViewportWidth, scroll.ViewportHeight);
      Size extent = new Size(scroll.ExtentWidth + this.roomAfterText, scroll.ExtentHeight);
      SetScrollDataMethod?.Invoke(this, new object[] { viewport, extent, this.ScrollOffset });
      return new Size(Math.Min(availableSize.Width, size.Width + this.roomAfterText), size.Height);
    }

    // A scroll viewer resized measures first without its Auto scroll bar, so a little wider, then again with it. With
    // Wrap on, AvalonEdit lays out every line (and builds every picture) again for each new width: twice per step.
    private bool ScrollBarComesBack(Size available) {
      IScrollInfo scroll = this;
      ScrollViewer owner = scroll.ScrollOwner;
      return owner != null && SetScrollDataMethod != null && !scroll.CanHorizontallyScroll && this.VisualLinesValid
        && owner.VerticalScrollBarVisibility == ScrollBarVisibility.Auto
        && owner.ComputedVerticalScrollBarVisibility != Visibility.Visible
        && available.Width > this.laidOutWidth
        && scroll.ExtentHeight > available.Height;
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) {
      base.OnPropertyChanged(e);
      if (e.Property == System.Windows.Documents.TextElement.FontSizeProperty && this.Document != null) {
        UseTextBoxTabs();
      }
    }
  }
}
