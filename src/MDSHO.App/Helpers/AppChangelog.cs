using System.Collections.Generic;
using System.IO;
using System.Linq;
using MDSHO.Common;

namespace MDSHO.Helpers {

  /// <summary>The CHANGELOG.md embedded in the app: the text of What's new, so it works offline.</summary>
  public static class AppChangelog {
    private const string ResourceName = "CHANGELOG.md";

    /// <summary>The versions What's new shows (<see cref="Changelog.Oldest"/> and newer), newest first.</summary>
    public static IReadOnlyList<ChangelogVersion> Read() {
      using (Stream stream = typeof(AppChangelog).Assembly.GetManifestResourceStream(ResourceName))
      using (StreamReader reader = new StreamReader(stream)) {
        return Changelog.Parse(reader.ReadToEnd()).Where(v => v.Version >= Changelog.Oldest).ToList();
      }
    }
  }
}
