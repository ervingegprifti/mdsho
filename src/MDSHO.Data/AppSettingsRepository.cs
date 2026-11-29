using System.Collections.Generic;
using System.Linq;
using MDSHO.Core;

namespace MDSHO.Data {

  /// <summary>The AppSettings table.</summary>
  internal sealed class AppSettingsRepository : RepositoryBase, IAppSettingsRepository {

    public string Get(string key) {
      return One<string>("SELECT Value FROM AppSettings WHERE Key = @key", new { key });
    }

    public Dictionary<string, string> GetMany(params string[] keys) {
      return Many<(string Key, string Value)>("SELECT Key, Value FROM AppSettings WHERE Key IN @keys", new { keys })
        .ToDictionary(r => r.Key, r => r.Value);
    }

    public void Set(string key, string value) {
      Run("INSERT INTO AppSettings (Key, Value) VALUES (@key, @value) ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value",
        new { key, value = value ?? "" });
    }

    public void Delete(string key) {
      Run("DELETE FROM AppSettings WHERE Key = @key", new { key });
    }
  }
}
