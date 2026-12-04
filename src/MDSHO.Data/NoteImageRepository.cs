using System;
using System.Collections.Generic;
using MDSHO.Core;

namespace MDSHO.Data {

  /// <summary>The NoteImages table (see <see cref="INoteImageRepository"/>).</summary>
  internal sealed class NoteImageRepository : RepositoryBase, INoteImageRepository {
    private const string Columns = "Hash, Png, Width, Height, AddedAt";

    public string Add(byte[] png, int width, int height) {
      string hash = NoteImageText.HashOf(png);
      Run("INSERT INTO NoteImages (Hash, Png, Width, Height, AddedAt) VALUES (@hash, @png, @width, @height, @addedAt) ON CONFLICT(Hash) DO NOTHING",
        new { hash, png, width, height, addedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
      return hash;
    }

    public NoteImage Get(string hash) {
      return One<NoteImage>("SELECT " + Columns + " FROM NoteImages WHERE Hash = @hash", new { hash });
    }

    public bool Exists(string hash) {
      return One<long>("SELECT count(*) FROM NoteImages WHERE Hash = @hash", new { hash }) > 0;
    }

    public List<NoteImage> GetAll() {
      return Many<NoteImage>("SELECT " + Columns + " FROM NoteImages ORDER BY Hash");
    }

    public List<string> Hashes() {
      return Many<string>("SELECT Hash FROM NoteImages ORDER BY Hash");
    }

    public long Bytes(IEnumerable<string> hashes) {
      List<string> list = new List<string>(hashes ?? Array.Empty<string>());
      return list.Count == 0 ? 0 : One<long>("SELECT coalesce(sum(length(Png)), 0) FROM NoteImages WHERE Hash IN @list", new { list });
    }

    public void Delete(string hash) {
      Run("DELETE FROM NoteImages WHERE Hash = @hash", new { hash });
    }
  }
}
