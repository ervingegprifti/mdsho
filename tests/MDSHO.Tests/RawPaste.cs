using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using MDSHO.Editors;

namespace MDSHO.Tests {

  /// <summary>
  /// Pastes text into an editor the way Ctrl+V does after reading the clipboard, without touching the real clipboard
  /// (the tests run on the owner's PC). Each kind of editor needs its own way in; a text box's paste is internal to WPF,
  /// so it is called by reflection.
  /// </summary>
  internal static class RawPaste {

    public static void Text(INoteEditor target, string text) {
      TextBox box = Xunit.Assert.IsType<TextBox>(target.InputElement);
      Assembly framework = typeof(TextBox).Assembly;
      Type editorType = framework.GetType("System.Windows.Documents.TextEditor", true);
      Type pasteType = framework.GetType("System.Windows.Documents.TextEditorCopyPaste", true);
      object editor = editorType.GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Single(m => m.Name == "_GetTextEditor").Invoke(null, new object[] { box });
      MethodInfo paste = pasteType.GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Single(m => m.Name == "_DoPaste");
      DataObject data = new DataObject();
      data.SetData(DataFormats.UnicodeText, text);
      paste.Invoke(null, new object[] { editor, data, false });
      WpfAppHost.Pump();
    }
  }
}
