using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using MDSHO.Common;
using MDSHO.Controls;

namespace MDSHO {

  /// <summary>
  /// The one MDSHO dialog for every message (see <see cref="MdshoMessage"/>): the title bar with the MDSHO logo, an Info or
  /// Warning icon, a bold first line, the text and an optional note, then OK, OK/Cancel, Yes/No or Yes/No/Cancel. The
  /// error windows build on it. Which buttons, the default and the answer of Esc or the close button come from
  /// <see cref="MessageRules"/>. The default button is the strong one. The keys work like a Windows message box: the focus
  /// starts on the default button (a question shows its focus ring at once), the arrow keys move between the buttons, and
  /// Y, N, C or O (alone or with Alt) answers.
  /// </summary>
  public partial class MessageWindow : Window {
    private readonly MessageButtons buttons;
    private readonly bool isQuestion;
    private FocusRing focusRing;

    /// <summary>The modifier keys held now. Tests replace it.</summary>
    public static Func<ModifierKeys> KeyboardModifiers = () => Keyboard.Modifiers;

    /// <summary>The answer: the button clicked, or the cancel answer when the window was closed another way.</summary>
    public MessageResult Result { get; private set; }

    /// <summary>Creates the dialog.</summary>
    /// <param name="title">The title; empty gives "MDSHO".</param>
    /// <param name="heading">The bold first line.</param>
    /// <param name="text">The text below it (hidden when empty).</param>
    /// <param name="icon">Info or Warning.</param>
    /// <param name="buttons">The buttons.</param>
    /// <param name="defaultResult">The default button; one the set has not gives the first.</param>
    /// <param name="solidIcons">The icon set: the panel's Solid icons setting for a message from a panel, solid otherwise.</param>
    public MessageWindow(string title, string heading, string text, MessageIcon icon, MessageButtons buttons, MessageResult defaultResult, bool solidIcons = true) {
      InitializeComponent();
      this.buttons = buttons;
      this.isQuestion = MessageRules.ButtonsOf(buttons).Count > 1;
      this.Title = string.IsNullOrWhiteSpace(title) ? "MDSHO" : title;
#if DEBUG
      this.Title += " DEBUG";
#endif
      ViewModels.IconGlyphs icons = new ViewModels.IconGlyphs(solidIcons);
      this.TitleBar.Glyph = icons.MDSHO;
      this.TitleBar.CloseGlyph = icons.Times;
      this.TextIcon.Text = icon == MessageIcon.Info ? icons.Info : icons.Warning;
      AutomationProperties.SetName(this.TextIcon, icon == MessageIcon.Info ? "Information" : "Warning");
      SetText(this.TextHeading, heading);
      SetText(this.TextMessage, text);
      SetText(this.TextNote, null);
      if (this.TextHeading.Visibility != Visibility.Visible) {
        this.TextMessage.Margin = new Thickness(0);
      }

      MessageResult cancel = MessageRules.CancelResultOf(buttons);
      MessageResult chosen = MessageRules.DefaultOf(buttons, defaultResult);
      bool first = true;
      foreach (MessageResult result in MessageRules.ButtonsOf(buttons)) {
        Button button = NewButton("Button" + result, MessageRules.Label(result), result == chosen ? "StyleStrongButton" : "StyleQuietButton");
        button.Margin = new Thickness(first ? 0 : 8, 0, 0, 0);
        button.IsDefault = result == chosen;
        button.IsCancel = result == cancel;
        ShowAccessKey(button, MessageRules.Label(result));
        if (result == chosen) {
          // Like a Windows message box, the focus starts on the default button.
          FocusManager.SetFocusedElement(this, button);
        }
        MessageResult answer = result;
        button.Click += (s, e) => {
          this.Result = answer;
          Close();
        };
        this.PanelButtons.Children.Add(button);
        first = false;
      }
      this.PreviewKeyDown += Window_PreviewKeyDown;
      if (this.isQuestion) {
        this.Loaded += (s, e) => ShowFocusRing();
        AddHandler(GotFocusEvent, new RoutedEventHandler((s, e) => ShowFocusRing()));
      }
    }

    // The ring around the focused button, also before any key is pressed: it shows what Enter does.
    private void ShowFocusRing() {
      if (this.focusRing != null) {
        AdornerLayer.GetAdornerLayer(this.focusRing.AdornedElement)?.Remove(this.focusRing);
        this.focusRing = null;
      }
      if (FocusManager.GetFocusedElement(this) is Button button && AdornerLayer.GetAdornerLayer(button) is AdornerLayer layer) {
        this.focusRing = new FocusRing(button);
        layer.Add(this.focusRing);
      }
    }

    /// <summary>A line below the text, e.g. where the details of an error went (hidden when empty).</summary>
    public string Note {
      get { return this.TextNote.Text; }
      set { SetText(this.TextNote, value); }
    }

    /// <summary>Adds a quiet button on the left of the button bar that runs <paramref name="onClick"/> and keeps the window open.</summary>
    public Button AddExtraButton(string name, string content, Action onClick) {
      Button button = NewButton(name, content, "StyleQuietButton");
      button.Margin = new Thickness(0, 0, 8, 0);
      button.Click += (s, e) => onClick?.Invoke();
      this.PanelExtraButtons.Children.Add(button);
      return button;
    }

    /// <summary>Closed without a button: Esc on a set without a cancel button, or the title bar's close button.</summary>
    protected override void OnClosing(CancelEventArgs e) {
      base.OnClosing(e);
      if (!e.Cancel && this.Result == MessageResult.None) {
        this.Result = MessageRules.CancelResultOf(this.buttons);
      }
    }

    // Like a Windows message box: the arrow keys move between the buttons (and wrap around), and a button's letter,
    // alone or with Alt, answers with it.
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e) {
      Key key = e.Key == Key.System ? e.SystemKey : e.Key;
      if (key == Key.Left || key == Key.Up || key == Key.Right || key == Key.Down) {
        e.Handled = MoveFocus(key == Key.Right || key == Key.Down ? 1 : -1);
      } else if (key >= Key.A && key <= Key.Z && (KeyboardModifiers() & (ModifierKeys.Control | ModifierKeys.Windows)) == 0) {
        MessageResult answer = MessageRules.ResultOfKey(this.buttons, (char)('A' + (key - Key.A)));
        if (answer != MessageResult.None) {
          e.Handled = true;
          this.Result = answer;
          Close();
        }
      }
    }

    private bool MoveFocus(int step) {
      System.Collections.Generic.List<Button> all = new System.Collections.Generic.List<Button>();
      all.AddRange(System.Linq.Enumerable.OfType<Button>(this.PanelExtraButtons.Children));
      all.AddRange(System.Linq.Enumerable.OfType<Button>(this.PanelButtons.Children));
      if (all.Count == 0) {
        return false;
      }
      int now = all.IndexOf(FocusManager.GetFocusedElement(this) as Button);
      int next = now < 0 ? 0 : (now + step + all.Count) % all.Count;
      FocusManager.SetFocusedElement(this, all[next]);
      all[next].Focus();
      return true;
    }

    // The first letter is underlined, like an access key that always shows. The content stays the plain label.
    private static void ShowAccessKey(Button button, string label) {
      FrameworkElementFactory panel = new FrameworkElementFactory(typeof(StackPanel));
      panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
      FrameworkElementFactory letter = new FrameworkElementFactory(typeof(TextBlock));
      letter.SetValue(TextBlock.TextProperty, label.Substring(0, 1));
      letter.SetValue(TextBlock.TextDecorationsProperty, TextDecorations.Underline);
      FrameworkElementFactory rest = new FrameworkElementFactory(typeof(TextBlock));
      rest.SetValue(TextBlock.TextProperty, label.Substring(1));
      panel.AppendChild(letter);
      panel.AppendChild(rest);
      button.ContentTemplate = new DataTemplate { VisualTree = panel };
      AutomationProperties.SetAccessKey(button, label.Substring(0, 1));
    }

    private Button NewButton(string name, string content, string style) {
      Button button = new Button {
        Name = name,
        Content = content,
        MinWidth = 80,
        Style = (Style)FindResource(style),
      };
      if (this.isQuestion) {
        button.FocusVisualStyle = null; // the window draws the ring itself
      }
      RegisterName(name, button);
      return button;
    }

    private static void SetText(TextBlock block, string text) {
      block.Text = text ?? "";
      block.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }
  }
}
