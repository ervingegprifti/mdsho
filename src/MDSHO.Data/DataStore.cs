using MDSHO.Core;

namespace MDSHO.Data {

  /// <summary>The SQLite implementation of <see cref="IDataStore"/>.</summary>
  internal sealed class SqliteDataStore : IDataStore {
    public IPanelRepository Panels { get; }
    public IPanelCloneRepository Clones { get; }
    public IShortcutRepository Shortcuts { get; }
    public INoteWindowRepository NoteWindows { get; }
    public IDefaultColorsRepository DefaultColors { get; }
    public IAppSettingsRepository AppSettings { get; }
    public IScreenSetupRepository ScreenSetups { get; }
    public IHistoryRepository History { get; }
    public IDeletedItemsRepository DeletedItems { get; }
    public INoteImageRepository NoteImages { get; }

    public SqliteDataStore() {
      Clones = new PanelCloneRepository();
      Shortcuts = new ShortcutRepository();
      NoteWindows = new NoteWindowRepository();
      DefaultColors = new DefaultColorsRepository();
      AppSettings = new AppSettingsRepository();
      ScreenSetups = new ScreenSetupRepository();
      History = new HistoryRepository();
      DeletedItems = new DeletedItemsRepository();
      NoteImages = new NoteImageRepository();
      Panels = new PanelRepository(Clones, DefaultColors);
    }

    public ITransactionScope BeginTransaction() {
      return new UnitOfWork();
    }

    public void Upgrade() {
      SchemaManager.Upgrade();
    }
  }

  /// <summary>
  /// Static access to the persistence layer for the view models, which are not built by the container. The app's
  /// composition root registers <see cref="CreateSqlite"/> in the container and sets <see cref="Current"/> to that
  /// instance; tests can replace <see cref="Current"/> with another <see cref="IDataStore"/>.
  /// The default store works on the database at <c>Paths.GetAppDataLocalDatabaseFilePath()</c>, resolved on every call.
  /// </summary>
  public static class DataStore {
    /// <summary>A new SQLite store (on the database at <c>Paths.GetAppDataLocalDatabaseFilePath()</c>).</summary>
    public static IDataStore CreateSqlite() {
      return new SqliteDataStore();
    }

    /// <summary>The store used by the application. Created at first use; replace it only at startup or in tests.</summary>
    public static IDataStore Current { get; set; } = CreateSqlite();

    /// <summary>Panels repository.</summary>
    public static IPanelRepository Panels { get { return Current.Panels; } }
    /// <summary>Clones repository.</summary>
    public static IPanelCloneRepository Clones { get { return Current.Clones; } }
    /// <summary>Shortcuts repository.</summary>
    public static IShortcutRepository Shortcuts { get { return Current.Shortcuts; } }
    public static INoteWindowRepository NoteWindows { get { return Current.NoteWindows; } }
    /// <summary>The default colours saved for panels and for notes.</summary>
    public static IDefaultColorsRepository DefaultColors { get { return Current.DefaultColors; } }
    /// <summary>App-wide settings on this PC.</summary>
    public static IAppSettingsRepository AppSettings { get { return Current.AppSettings; } }
    /// <summary>Screen setups and window places on this PC.</summary>
    public static IScreenSetupRepository ScreenSetups { get { return Current.ScreenSetups; } }
    /// <summary>The History table.</summary>
    public static IHistoryRepository History { get { return Current.History; } }
    /// <summary>The deleted panels and buttons, kept for sync.</summary>
    public static IDeletedItemsRepository DeletedItems { get { return Current.DeletedItems; } }
    /// <summary>The images pasted in notes.</summary>
    public static INoteImageRepository NoteImages { get { return Current.NoteImages; } }

    /// <summary>Begin a transaction scope. Use: <c>using (var tx = DataStore.BeginTransaction()) { ...; tx.Commit(); }</c></summary>
    public static ITransactionScope BeginTransaction() {
      return Current.BeginTransaction();
    }

    /// <summary>The version of the database file, or null when there is none yet (a new install). Never creates or
    /// changes the file.</summary>
    public static int? DatabaseFileVersion() {
      return SchemaManager.FileVersion();
    }

    /// <summary>The version of the database file when an upgrade is due (it is older than this MDSHO), else null (no
    /// database yet, or up to date). Never creates or changes the file.</summary>
    public static int? VersionBeforeUpgrade() {
      return SchemaManager.VersionBeforeUpgrade();
    }

    /// <summary>Create the database if missing and apply the pending schema migrations.</summary>
    public static void Upgrade() {
      Current.Upgrade();
    }
  }

}
