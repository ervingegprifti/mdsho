using CommunityToolkit.Mvvm.ComponentModel;
using MDSHO.Common;

namespace MDSHO.ViewModels {

  /// <summary>The characters of the icon font; the solid or the outline set, depending on the Solid icons setting.</summary>
  public partial class IconGlyphs : ObservableObject {
    /// <summary>True for the solid set, false for the outline set. Changing it raises PropertyChanged for every glyph.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MDSHO), nameof(Times), nameof(Rename), nameof(Settings), nameof(Clone), nameof(Clones), nameof(DockLeft),
      nameof(DockRight), nameof(Shortcuts), nameof(Shortcut), nameof(Plus), nameof(Delete), nameof(Cut), nameof(Copy),
      nameof(Paste), nameof(Send), nameof(Database), nameof(Command), nameof(Bookmark), nameof(Share), nameof(Star),
      nameof(Folder), nameof(Globe), nameof(Warning), nameof(Run), nameof(Wizard), nameof(Info), nameof(Desktop), nameof(Brush),
      nameof(Comment), nameof(Note), nameof(PinOff), nameof(PinOn), nameof(Ok), nameof(WrapText), nameof(Heart), nameof(Snippet), nameof(Hotkey), nameof(Duplicate), nameof(WhatsNew), nameof(Font), nameof(Time), nameof(More))]
    private bool solidIcons;

    /// <summary>Icon font character of the MDSHO logo.</summary>
    public string MDSHO { get { return this.SolidIcons ? UnicodeText.FromHex("e900") : UnicodeText.FromHex("e901"); } }
    /// <summary>Icon font character for Times.</summary>
    public string Times { get { return this.SolidIcons ? UnicodeText.FromHex("e902") : UnicodeText.FromHex("e903"); } }
    /// <summary>Icon font character for Rename.</summary>
    public string Rename { get { return this.SolidIcons ? UnicodeText.FromHex("e904") : UnicodeText.FromHex("e905"); } }
    /// <summary>Icon font character for Settings.</summary>
    public string Settings { get { return this.SolidIcons ? UnicodeText.FromHex("e906") : UnicodeText.FromHex("e907"); } }
    /// <summary>Icon font character for one clone (the title icon of a clone panel).</summary>
    public string Clone { get { return this.SolidIcons ? UnicodeText.FromHex("e908") : UnicodeText.FromHex("e909"); } }
    /// <summary>Icon font character for Clones.</summary>
    public string Clones { get { return this.SolidIcons ? UnicodeText.FromHex("e90a") : UnicodeText.FromHex("e90b"); } }
    /// <summary>Icon font character for DockLeft.</summary>
    public string DockLeft { get { return this.SolidIcons ? UnicodeText.FromHex("e90c") : UnicodeText.FromHex("e90d"); } }
    /// <summary>Icon font character for DockRight.</summary>
    public string DockRight { get { return this.SolidIcons ? UnicodeText.FromHex("e910") : UnicodeText.FromHex("e911"); } }
    /// <summary>Icon font character for Shortcuts.</summary>
    public string Shortcuts { get { return this.SolidIcons ? UnicodeText.FromHex("e914") : UnicodeText.FromHex("e915"); } }
    /// <summary>Icon font character for Shortcut.</summary>
    public string Shortcut { get { return this.SolidIcons ? UnicodeText.FromHex("e916") : UnicodeText.FromHex("e917"); } }
    /// <summary>Icon font character for Plus.</summary>
    public string Plus { get { return this.SolidIcons ? UnicodeText.FromHex("e91a") : UnicodeText.FromHex("e91b"); } }
    /// <summary>Icon font character for Delete.</summary>
    public string Delete { get { return this.SolidIcons ? UnicodeText.FromHex("e91c") : UnicodeText.FromHex("e91d"); } }
    /// <summary>Icon font character for Cut.</summary>
    public string Cut { get { return this.SolidIcons ? UnicodeText.FromHex("e91e") : UnicodeText.FromHex("e91f"); } }
    /// <summary>Icon font character for Copy.</summary>
    public string Copy { get { return this.SolidIcons ? UnicodeText.FromHex("e920") : UnicodeText.FromHex("e921"); } }
    /// <summary>Icon font character for Paste.</summary>
    public string Paste { get { return this.SolidIcons ? UnicodeText.FromHex("e922") : UnicodeText.FromHex("e923"); } }
    /// <summary>Icon font character for Send.</summary>
    public string Send { get { return this.SolidIcons ? UnicodeText.FromHex("e934") : UnicodeText.FromHex("e935"); } }
    /// <summary>Icon font character for Database.</summary>
    public string Database { get { return this.SolidIcons ? UnicodeText.FromHex("e938") : UnicodeText.FromHex("e939"); } }
    /// <summary>Icon font character for Command.</summary>
    public string Command { get { return this.SolidIcons ? UnicodeText.FromHex("e93a") : UnicodeText.FromHex("e93b"); } }
    /// <summary>Icon font character for Bookmark.</summary>
    public string Bookmark { get { return this.SolidIcons ? UnicodeText.FromHex("e93c") : UnicodeText.FromHex("e93d"); } }
    /// <summary>Icon font character for Share.</summary>
    public string Share { get { return this.SolidIcons ? UnicodeText.FromHex("e93e") : UnicodeText.FromHex("e93f"); } }
    /// <summary>Icon font character for Star.</summary>
    public string Star { get { return this.SolidIcons ? UnicodeText.FromHex("e940") : UnicodeText.FromHex("e941"); } }
    /// <summary>Icon font character for Folder (added in font v1.13).</summary>
    public string Folder { get { return this.SolidIcons ? UnicodeText.FromHex("e944") : UnicodeText.FromHex("e945"); } }
    /// <summary>Icon font character for Globe, used for web links (added in font v1.13).</summary>
    public string Globe { get { return this.SolidIcons ? UnicodeText.FromHex("e946") : UnicodeText.FromHex("e947"); } }
    /// <summary>Icon font character for Warning, used for a shortcut whose target file or folder is missing.</summary>
    public string Warning { get { return this.SolidIcons ? UnicodeText.FromHex("e92c") : UnicodeText.FromHex("e92d"); } }
    /// <summary>Icon font character for Run, used for run command buttons (added in font v1.14 at the codes of the removed unknown icon).</summary>
    public string Run { get { return this.SolidIcons ? UnicodeText.FromHex("e948") : UnicodeText.FromHex("e949"); } }
    /// <summary>Icon font character for Wizard, used for the Examples button of the Run Command window (added in font v1.14).</summary>
    public string Wizard { get { return this.SolidIcons ? UnicodeText.FromHex("e94a") : UnicodeText.FromHex("e94b"); } }

    /// <summary>The comment icon: the comment marker on a button, the Comment window and the Comment... menu item (added in font v1.15).</summary>
    public string Comment { get { return this.SolidIcons ? UnicodeText.FromHex("e94c") : UnicodeText.FromHex("e94d"); } }

    /// <summary>The note icon: note buttons, the Note window and the Edit note... menu item (added in font v1.15).</summary>
    public string Note { get { return this.SolidIcons ? UnicodeText.FromHex("e94e") : UnicodeText.FromHex("e94f"); } }

    /// <summary>The pin of a Note window while it is not kept on top: a thumbtack pointing left (added in font v1.15).</summary>
    public string PinOff { get { return this.SolidIcons ? UnicodeText.FromHex("e950") : UnicodeText.FromHex("e951"); } }

    /// <summary>The pin of a Note window while it is kept on top: a thumbtack pointing down (added in font v1.15).</summary>
    public string PinOn { get { return this.SolidIcons ? UnicodeText.FromHex("e952") : UnicodeText.FromHex("e953"); } }

    /// <summary>The ok icon: OK in the Comment window's title bar (added in font v1.16).</summary>
    public string Ok { get { return this.SolidIcons ? UnicodeText.FromHex("e954") : UnicodeText.FromHex("e955"); } }

    /// <summary>The wrap text icon: wrap text on or off in the Note and Comment windows (added in font v1.17).</summary>
    public string WrapText { get { return this.SolidIcons ? UnicodeText.FromHex("e956") : UnicodeText.FromHex("e957"); } }

    /// <summary>The brush icon (the colours button of a Note window and the Note colours window).</summary>
    public string Brush { get { return this.SolidIcons ? UnicodeText.FromHex("e932") : UnicodeText.FromHex("e933"); } }

    /// <summary>The desktop icon (Bring MDSHO windows and Bring other windows to this screen, in the tray and panel title menus).</summary>
    public string Desktop { get { return this.SolidIcons ? UnicodeText.FromHex("e92e") : UnicodeText.FromHex("e92f"); } }

    /// <summary>The heart icon: Support MDSHO in About and the panel title menu (added in font v1.18).</summary>
    public string Heart { get { return this.SolidIcons ? UnicodeText.FromHex("e958") : UnicodeText.FromHex("e959"); } }

    /// <summary>The snippet icon: snippet buttons, New snippet, Edit snippet... and the snippet editor (added in font v1.20).</summary>
    public string Snippet { get { return this.SolidIcons ? UnicodeText.FromHex("e95a") : UnicodeText.FromHex("e95b"); } }

    /// <summary>
    /// The hotkey icon: hotkey buttons, New hotkey, Edit hotkey... and the Edit hotkey window. For now the letter K in
    /// <see cref="HotkeyFont"/> in both sets; when the icon font gets a hotkey glyph, return it here and point
    /// <see cref="HotkeyFont"/> at the icon font. These two are the only places to change.
    /// </summary>
    public string Hotkey { get { return "K"; } }
    /// <summary>The Duplicate icon, in Segoe UI Symbol: two squares, for both icon sets until the icon font has one.</summary>
    public string Duplicate { get { return "\u29C9"; } }
    /// <summary>The font of <see cref="Hotkey"/>: a text font while the icon is the letter K.</summary>
    public const string HotkeyFont = "Segoe UI Semibold";

    /// <summary>
    /// The What's new icon in the menus and in the title bars of its windows. For now an asterisk of
    /// <see cref="WhatsNewFont"/>: a heavy one in the solid set, one with an open middle in the outline set. When the icon
    /// font gets an asterisk, return it here and make <see cref="WhatsNewFont"/> null (the icon font); nothing else changes.
    /// </summary>
    public string WhatsNew { get { return this.SolidIcons ? "\u2731" : "\u2732"; } }
    /// <summary>The font of <see cref="WhatsNew"/>; null means the icon font.</summary>
    public const string WhatsNewFont = "Segoe UI Symbol";

    /// <summary>The font icon: the font button in the title bar of notes and the snippet editor (added in font v1.21).</summary>
    public string Font { get { return this.SolidIcons ? UnicodeText.FromHex("e95c") : UnicodeText.FromHex("e95d"); } }

    /// <summary>The time icon: the text history button in the title bar of notes, comments and snippets (added in font v1.22).</summary>
    public string Time { get { return this.SolidIcons ? UnicodeText.FromHex("e95e") : UnicodeText.FromHex("e95f"); } }

    /// <summary>
    /// The More options button of the note, comment and snippet title bars: three dots as text (no glyph is planned), bold
    /// with solid icons. A glyph of the icon font here would still work: the button switches to the icon font itself.
    /// </summary>
    public string More { get { return "•••"; } }

    /// <summary>Icon font character for Info, used for the About window and the About menu items.</summary>
    public string Info { get { return this.SolidIcons ? UnicodeText.FromHex("e92a") : UnicodeText.FromHex("e92b"); } }

    /// <summary>The first icon of a shortcut of this kind, in the current (solid or outline) set.</summary>
    public string ForKind(ShortcutTargetKind kind) {
      switch (kind) {
        case ShortcutTargetKind.Folder: return this.Folder;
        case ShortcutTargetKind.WebLink: return this.Globe;
        case ShortcutTargetKind.Missing: return this.Warning;
        case ShortcutTargetKind.Command: return this.Run;
        case ShortcutTargetKind.Note: return this.Note;
        case ShortcutTargetKind.Snippet: return this.Snippet;
        case ShortcutTargetKind.Hotkey: return this.Hotkey;
        case ShortcutTargetKind.Group: return this.Shortcuts;
        default: return this.Shortcut;
      }
    }


    /// <summary>Creates the set (solid or outline).</summary>
    public IconGlyphs(bool solidIcons) {
      this.solidIcons = solidIcons;
    }

  }

}