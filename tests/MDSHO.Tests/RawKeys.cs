using System;
using System.Windows;
using System.Windows.Input;

namespace MDSHO.Tests {

  /// <summary>
  /// Key presses as Windows delivers them to WPF: through the InputManager, so the focused control's own key handling and
  /// the keyboard navigation run, without touching the real keyboard. See <see cref="RawMouse"/>.
  /// </summary>
  internal static class RawKeys {

    /// <summary>Gives <paramref name="target"/> the keyboard focus and presses a key there, with Ctrl and Shift as given.</summary>
    public static void Press(UIElement target, Key key, ModifierKeys modifiers = ModifierKeys.None) {
      Focus(target);
      PresentationSource source = PresentationSource.FromVisual(target);
      byte[] keys = new byte[256];
      GetKeyboardState(keys);
      byte[] saved = (byte[])keys.Clone();
      keys[0x10] = keys[0xA0] = (byte)((modifiers & ModifierKeys.Shift) != 0 ? 0x80 : 0);
      keys[0x11] = keys[0xA2] = (byte)((modifiers & ModifierKeys.Control) != 0 ? 0x80 : 0);
      keys[0x12] = keys[0xA4] = 0;
      SetKeyboardState(keys);
      try {
        InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        WpfAppHost.Pump();
      } finally {
        SetKeyboardState(saved);
      }
    }

    /// <summary>
    /// Presses a key at <paramref name="target"/> with Alt held (and Shift with <paramref name="shift"/>): Windows calls
    /// it a system key. True when something used it.
    /// </summary>
    public static bool PressWithAlt(UIElement target, Key key, bool shift) {
      Focus(target);
      bool used = false;
      RawMouse.WithKeys(alt: true, shift, () => used = System(target, key, Keyboard.PreviewKeyDownEvent));
      return used;
    }

    /// <summary>Lets go of Alt at <paramref name="target"/>; true when something used that, so Windows opens no menu.</summary>
    public static bool ReleaseAlt(UIElement target) => System(target, Key.LeftAlt, Keyboard.PreviewKeyUpEvent);

    private static bool System(UIElement target, Key key, RoutedEvent what) {
      KeyEventArgs args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), Environment.TickCount, key) { RoutedEvent = what };
      typeof(KeyEventArgs).GetMethod("MarkSystem", global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.NonPublic).Invoke(args, null);
      bool used = InputManager.Current.ProcessInput(args);
      WpfAppHost.Pump();
      return used;
    }

    /// <summary>Types text into <paramref name="target"/>, as the keyboard does after the keys are turned into letters.</summary>
    public static void Type(UIElement target, string text) {
      Focus(target);
      TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, (IInputElement)target, text));
      WpfAppHost.Pump();
    }

    private static void Focus(UIElement target) {
      target.Focus();
      WpfAppHost.Pump();
      Xunit.Assert.True(target.IsKeyboardFocused, "The editor did not get the keyboard focus");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetKeyboardState(byte[] keys);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetKeyboardState(byte[] keys);
  }
}
