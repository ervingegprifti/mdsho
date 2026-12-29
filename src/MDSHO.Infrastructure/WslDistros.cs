using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;
using MDSHO.Common;

namespace MDSHO.Infrastructure {

  /// <summary>
  /// The Linux systems (WSL) of this Windows user, read from the registry. wsl.exe is never run: without WSL it offers to
  /// install it.
  /// </summary>
  public sealed class WslDistros {
    /// <summary>The registry key under HKEY_CURRENT_USER; each system is a subkey.</summary>
    public const string RegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Lxss";

    private readonly Func<IEnumerable<string>> readNames;

    /// <summary>Reads the real registry.</summary>
    public WslDistros() : this(ReadRegistry) { }

    /// <summary>Reads the names with <paramref name="readNames"/> (tests give a fake one).</summary>
    public WslDistros(Func<IEnumerable<string>> readNames) {
      this.readNames = readNames ?? throw new ArgumentNullException(nameof(readNames));
    }

    /// <summary>
    /// True when the system is installed; for an empty name, when any is. A failed read counts as installed, so a button
    /// still opens.
    /// </summary>
    public bool IsInstalled(string name) {
      try {
        return this.readNames().Any(n => string.IsNullOrEmpty(name) || n.Equals(name, StringComparison.OrdinalIgnoreCase));
      } catch (Exception ex) {
        AppLog.Warning(ex, "The Linux systems (WSL) of this PC could not be read");
        return true;
      }
    }

    private static IEnumerable<string> ReadRegistry() {
      List<string> names = new List<string>();
      using (RegistryKey root = Registry.CurrentUser.OpenSubKey(RegistryKey)) {
        if (root != null) {
          foreach (string id in root.GetSubKeyNames()) {
            using (RegistryKey key = root.OpenSubKey(id)) {
              if (key?.GetValue("DistributionName") is string name && name.Length > 0) {
                names.Add(name);
              }
            }
          }
        }
      }
      return names;
    }
  }
}
