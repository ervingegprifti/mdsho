using System;
using System.Collections.Generic;
using MDSHO.Common;

namespace MDSHO.Data {

  /// <summary>
  /// Icons, Single click to open and Show version in title: settings of the whole app on this PC (database version 29;
  /// before, each panel had its own). Saved in AppSettings as <c>On</c> or <c>Off</c>; never exported or synced.
  /// </summary>
  public static class LookSettings {
    /// <summary>On = solid icons, Off = outlined. Without a row: on.</summary>
    public const string SolidIconsKey = "SolidIcons";
    /// <summary>On = one click opens a button, Off = double click. Without a row: off.</summary>
    public const string SingleClickToOpenKey = "SingleClickToOpen";
    /// <summary>On = panel title bars show the MDSHO version. Without a row: on.</summary>
    public const string ShowVersionInTitleKey = "ShowVersionInTitle";

    /// <summary>True for solid icons.</summary>
    public static bool SolidIcons { get { return Read(SolidIconsKey, true); } set { Write(SolidIconsKey, value); } }
    /// <summary>True when one click opens a button.</summary>
    public static bool SingleClickToOpen { get { return Read(SingleClickToOpenKey, false); } set { Write(SingleClickToOpenKey, value); } }
    /// <summary>True when panel title bars show the MDSHO version.</summary>
    public static bool ShowVersionInTitle { get { return Read(ShowVersionInTitleKey, true); } set { Write(ShowVersionInTitleKey, value); } }

    /// <summary>All three in one query: solid icons, single click, version in title.</summary>
    public static (bool SolidIcons, bool SingleClickToOpen, bool ShowVersionInTitle) ReadAll() {
      Dictionary<string, string> saved = null;
      try {
        saved = DataStore.AppSettings.GetMany(SolidIconsKey, SingleClickToOpenKey, ShowVersionInTitleKey);
      } catch (Exception ex) {
        AppLog.Warning(ex, "The look settings could not be read; they have their defaults");
      }
      saved = saved ?? new Dictionary<string, string>();
      return (Parse(saved.GetValueOrDefault(SolidIconsKey), true), Parse(saved.GetValueOrDefault(SingleClickToOpenKey), false),
        Parse(saved.GetValueOrDefault(ShowVersionInTitleKey), true));
    }

    private static bool Read(string key, bool fallback) {
      string text = null;
      try {
        text = DataStore.AppSettings.Get(key);
      } catch (Exception ex) {
        AppLog.Warning(ex, "The setting {Key} could not be read; it has its default", key);
      }
      return Parse(text, fallback);
    }

    private static bool Parse(string text, bool fallback) {
      if (string.Equals(text, "On", StringComparison.OrdinalIgnoreCase)) {
        return true;
      }
      if (string.Equals(text, "Off", StringComparison.OrdinalIgnoreCase)) {
        return false;
      }
      return fallback;
    }

    private static void Write(string key, bool value) {
      DataStore.AppSettings.Set(key, value ? "On" : "Off");
    }
  }
}
