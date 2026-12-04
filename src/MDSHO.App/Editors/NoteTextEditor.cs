using System.Reflection;
using System.Windows;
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

    /// <summary>To be called before lines are laid out; AvalonEdit measures its own width anew after a font change.</summary>
    public void UseTextBoxTabs() {
      // Reading a metric first makes AvalonEdit measure its own, which would else replace ours later.
      _ = this.DefaultLineHeight;
      SpaceWidthField?.SetValue(this, 4 * (double)GetValue(System.Windows.Documents.TextElement.FontSizeProperty));
    }

    protected override Size MeasureOverride(Size availableSize) {
      UseTextBoxTabs();
      return base.MeasureOverride(availableSize);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) {
      base.OnPropertyChanged(e);
      if (e.Property == System.Windows.Documents.TextElement.FontSizeProperty && this.Document != null) {
        UseTextBoxTabs();
      }
    }
  }
}
