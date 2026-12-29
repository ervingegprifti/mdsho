using System;
using System.Linq;

namespace MDSHO.Core {

  /// <summary>
  /// What MDSHO remembers about the file or folder a button opens, on this PC (Shortcuts.TargetState). It learns it when
  /// the button is made or used and never looks on its own: looking can wake a disk, wait for a server or make Windows
  /// open a window.
  /// </summary>
  public static class TargetStates {
    /// <summary>Not known yet: the icon goes by the name.</summary>
    public const long Unknown = 0;
    /// <summary>A file.</summary>
    public const long File = 1;
    /// <summary>A folder.</summary>
    public const long Folder = 2;
    /// <summary>It could not be found when the button was last used.</summary>
    public const long Missing = 3;

    /// <summary>True when the path looks like a folder by its text: no file type at the end of its last part.</summary>
    public static bool LooksLikeFolder(string path) {
      string name = (path ?? "").Trim();
      if (name.Length == 0 || name.StartsWith("::", StringComparison.Ordinal)) {
        return false;
      }
      name = name.Substring(name.LastIndexOfAny(new[] { '\\', '/' }) + 1);
      int dot = name.LastIndexOf('.');
      // ".ssh" and "Ubuntu-24.04" are folders, "song.mp3" is a file.
      return dot <= 0 || !name.Substring(dot + 1).Any(char.IsLetter);
    }
  }
}
