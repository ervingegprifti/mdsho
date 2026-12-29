using System;

namespace MDSHO.Common {

  /// <summary>
  /// Tells paths inside Linux (WSL) apart by their text only. Looking at such a path starts the Linux system, or makes
  /// Windows offer to install WSL where it is missing, so MDSHO never does it on its own.
  /// </summary>
  public static class WslPath {
    private static readonly string[] Hosts = { "wsl.localhost", "wsl$" };
    private static readonly string[] LongPrefixes = { @"\\?\UNC\", @"\\.\UNC\" };

    /// <summary>True for a path on \\wsl.localhost or \\wsl$.</summary>
    public static bool Is(string path) {
      return TryGetDistro(path, out _);
    }

    /// <summary>True for a WSL path, with the name of its Linux system ("" when the path has none).</summary>
    public static bool TryGetDistro(string path, out string distro) {
      distro = "";
      if (string.IsNullOrWhiteSpace(path)) {
        return false;
      }
      string rest = path.Trim().Trim('"');
      if (rest.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) {
        rest = Uri.UnescapeDataString(rest.Substring("file:".Length));
      }
      rest = rest.Replace('/', '\\');
      if (!rest.StartsWith(@"\\", StringComparison.Ordinal)) {
        return false;
      }
      foreach (string prefix in LongPrefixes) {
        if (rest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
          rest = rest.Substring(prefix.Length);
          break;
        }
      }
      string[] parts = rest.TrimStart('\\').Split('\\');
      if (!Array.Exists(Hosts, h => h.Equals(parts[0], StringComparison.OrdinalIgnoreCase))) {
        return false;
      }
      distro = parts.Length > 1 ? parts[1] : "";
      return true;
    }
  }
}
