# Changelog

All notable changes to MDSHO are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
The MSIX package version uses four parts (`Major.Minor.Patch.0`); the fourth part is reserved by the Microsoft Store.

## [2.5.3]

### Fixed

- Typing and selecting text in a note no longer stalls for a moment while sync runs.

## [2.5.2]

### Added

- The **Enjoying MDSHO?** prompt has an **I already rated** link, so it stops asking if you rated in the Store.

## [2.5.1]

### Fixed

- The run command window no longer jumps when you tick an option or set the folder.

## [2.5.0]

### Added

- Run commands can hide the console window: tick **Hide the console window** in the run command window, for
  programs such as scrcpy that open their own window.

## [2.4.0]

### Added

- Notes can have a comment, like other buttons: right-click a note and choose **Comment...**.

## [2.3.1]

### Changed

- The hotkey window's **Test** button sends at once (when you let go of the mouse button) instead of after 3 seconds.

### Fixed

- Button text in MDSHO's windows is no longer cut off at the bottom (letters like y, g and p).
- The hotkey window's Keys box is as high as the **Other keys** button next to it.

## [2.3.0]

### Added

- Hotkey buttons: **New hotkey** makes a button that sends a key combination, such as Alt+O, to an app you pick.
  A double-click brings the app to the front and presses the keys there. If the app isn't open, MDSHO says so, or
  starts it first if you choose that.

## [2.2.32]

### Changed

- A clone panel shows the clone icon in its title bar instead of " (Clone)" after its name.

## [2.2.31]

### Added

- Ctrl+D duplicates the line (or the selection) in a note, comment or snippet, as in Notepad++.

## [2.2.30]

### Fixed

- With Wrap text off, a long line in a note is cut at the same place whether the scroll bar shows or not.

## [2.2.29]

### Fixed

- In a note, the last letters of a line no longer hide under the scroll bar when it shows.

## [2.2.28]

### Fixed

- Resizing a note with a picture could freeze the screen.

## [2.2.27]

### Fixed

- In a note, the caret shows where you click at once, not a moment later.
- Resizing a note with pictures no longer freezes for a moment.

## [2.2.26]

### Fixed

- Clicking a button with a long name no longer scrolls the panel sideways.

## [2.2.25]

### Fixed

- Bring panels to this screen also brings open note, comment and snippet windows.

## [2.2.24]

### Fixed

- Typing in a note, comment or snippet no longer pauses now and then while sync runs.
- Clicking the padding right of a wrapped row, or beside an empty last line, puts the caret on that row.

## [2.2.23]

### Added

- Paste pictures into a note: screenshots, copied images and image files show inline where you paste them.
  Exports, backups and sync carry them. Database version 33; a PC with an older MDSHO stops syncing once a
  synced note holds a picture.

## [2.2.22]

### Fixed

- With paragraph marks on, the ¶ at the end of a note's longest line no longer gets cut off at the right edge.

## [2.2.21]

### Changed

- The Note window has a new text editor. It looks and works as before, but big notes open and scroll much
  faster.

## [2.2.20]

### Fixed

- Note, comment and snippet windows take tabs: **Tab** types a tab (**Ctrl+Tab** moves on), and pasted tabs
  stay tabs instead of turning into spaces.

## [2.2.19]

### Added

- A **Show paragraph marks** button (¶) in the Note window's title bar, also in its title menu. It shows
  · for spaces, → for tabs, ¶ where you pressed Enter and ↵ where a long line wraps, in the title bar colour. Each
  note keeps its own setting; it is off at first.

### Changed

- The **Midnight** colours have a lighter title bar, so the marks show. Notes that use Midnight get it too.

## [2.2.18]

### Changed

- Dialog buttons look like Claude's: the main button is black in Light and off-white in Dark; the others are
  plain with a thin border.
- Tooltips are near-black with white text and rounded corners, in both themes; long ones wrap.
- The footer of every dialog has the window's own colour.

## [2.2.17]

### Added

- A **Wrap text** button in the title bar of the **Run command** window wraps **Arguments** and **Will run as**.
  Each run command keeps its own setting; it is off at first.

### Changed

- **Will run as** no longer wraps by default; long lines scroll sideways like **Arguments**.

## [2.2.16]

### Added

- The **Restore** list has a **Reason** column: Daily, On exit, Manual, App update, App and DB update, or Before sync.
- A backup is made at the first start of every new version, not only when the database changes.

### Changed

- In the **Restore** list, **PC** is now **Who**, and the window is bigger so every column shows in full.
- Every backup of this PC counts toward **Backups to keep**, whatever its reason.

## [2.2.15]

### Added

- A **Keep on top** pin in the title bar of every panel and clone, left of the dock buttons, also in the title menu under
  **This panel**. Each panel and clone keeps its own setting over a restart, on this PC only (it is never synced). Notes
  you open still show above pinned panels.

### Changed

- Buttons have one strong look for the button Enter presses and one quiet look for every other one, in every window and
  in both themes. The panel title bar buttons show a tint of the title text colour on hover and press.
- In every question the default button is the strong one and shows its focus ring at once. Yes/No questions default to
  **No**.
- The footer of the messages has the title bar's colour in the Light theme too.
- Comment and snippet windows shake too when you click behind them, and a shaking dialog always ends where it started.
- The sync dot's tooltip tells the times as of the moment it opens.

### Fixed

- When a panel closes (for example because another PC deleted it), every dialog over it closes first, so MDSHO no longer
  stays unclickable. Questions count as **No**, comments and snippets are saved, and typing that can't be saved is offered
  with **Copy text**.
- Adding or removing a note highlight no longer drops highlights in a colour that only a newer MDSHO knows.

## [2.2.14]

### Added

- The list of backups in **Settings** > **Backups** > **Restore...** shows the size of each backup.

## [2.2.13]

### Changed

- The note's selected-text menu now shows the **Highlight selected text** colours first, followed by Cut, Copy and Paste.

## [2.2.12]

### Added

- **Restart MDSHO** in the panel title menu and the tray menu, just above **Exit MDSHO**. It asks first, then closes the
  current instance and opens it again.

## [2.2.11]

### Added

- Modal dialogs now shake briefly when you click an MDSHO window behind them, showing which window must be closed before
  you can go on. The Windows sound still plays; the shake works with the sound off.

## [2.2.10]

### Fixed

- When another PC deleted a panel while its Settings or Colours window was open, the dialog disappeared but kept its
  modal loop running, leaving the other panels unclickable until MDSHO was restarted. The dialog now closes before its
  panel, so the sync removes the panel cleanly.

## [2.2.9]

### Added

- A seventh highlight colour for notes: **Galazio**, a see-through blue-green that stays distinct from blue.

### Changed

- The **Mark** row's cyan is now **Galazio**, the same light blue-green as the note highlight. The row runs from warm
  to cold: yellow, orange and red, then green yellow, green, Galazio, blue and blue violet from light to dark, with white
  and black last.

## [2.2.7]

### Changed

- The sync dot stays in every panel's title bar: a hollow circle while sync is off, a steady dot while connected, fading
  while a sync runs, and orange when something is wrong. Click it in any state to open Settings > Sync; the connected
  dot no longer disappears.

## [2.2.6]

### Changed

- The sync dot now takes the colour of its panel's title instead of always being blue, so it no longer clashes with
  the title. It is still orange when something is wrong.

## [2.2.5]

### Added

- **Sync through Google Drive or OneDrive** without their desktop apps: in Settings > Sync, choose **Sync through**,
  then **Connect...** and sign in in your browser. MDSHO sees only its own files: a "MDSHO Sync" folder in Google Drive,
  or its app folder in OneDrive. Every PC must use the same choice; a PC set to another one says so and changes nothing.
- **Sync dot** a little after each panel's title: blue, fading away and back, while a sync runs longer than a second;
  orange when something is wrong. Point at it for the status; click it to open Settings > Sync.
- **Keep my backups here too** on the Sync page: each backup of this PC also goes to the sync place, so any PC can
  restore it.
- **Restore...** in Settings > Backups: one list of the backups of this PC and of the sync place, by date and PC, and
  **Browse...** for any zip. It replaces Import data.
- **Settings...** in the tray menu.
- **Set name the same as value** for run commands: the button takes its command line as its name.
- A sixth highlight colour for notes: purple.
- Database version 29: export your data before installing.

### Changed

- **Settings has no Apply button**: every change takes effect at once. Long messages show in the window's footer.
  Every page has a label above each control; an (i) explains only what the label can't.
- Settings has four pages: **General** (first, now with the screen and keyboard settings), **Appearance**, **Backups**
  and **Sync**. Labels say what they do, for example **Open buttons with one click instead of two**.
- **Icons**, **Open buttons with one click instead of two** and **Show app version in title** are for every panel on
  this PC, no longer set per panel. Your first panel's choices are kept.
- **Sync runs when something changes**, not on a timer: about 2 seconds after a change here, when another PC writes to
  the sync folder, and for Google Drive and OneDrive at start, when the PC wakes or unlocks, and on Bring panels to
  front. Nothing runs while all is quiet. When the sync place can't be reached it tries again, less and less often.
- The Sync page says what it syncs: **Sync shortcuts between PCs**, **Keep this PC's shortcuts in sync with my other
  PCs** and "Shortcuts synced today at 18:41.".
- The Sync page starts syncing as soon as the place is ready (right after Connect, or after picking the folder). One
  button switches between **Connect...** and **Disconnect**, OneDrive shows the account's email, and choosing another
  place while syncing asks first. **Sync through** lists OneDrive first; a PC that already syncs through a folder keeps
  Folder. **Sync now** is at the bottom with the status after it.
- A big sync shows its percent, the time left and a bar under **Sync now** ("84 of 200 files"); a normal one shows
  "Syncing" with moving dots.
- Export data and Import data left the tray and panel menus: **Export...** and **Restore...** are in Settings > Backups.
- A panel's title bar ends with **More options** (•••), which opens the title menu (Alt+F too). Clone to all screens
  moved into that menu; a clone keeps its × button.
- **Every menu is regrouped**: the items used most come first, related items sit together (some under a grey title),
  settings come near the end and Delete or Exit last. The menus say **panel** where they said window, for example
  **New panel**, **Rename panel** and **Delete panel...**. The panel menu splits into **This panel** and **All
  panels**, with Rate, Share, Support, Browse app data and About in an **MDSHO** submenu. A button's menu starts with
  its main action (Edit..., Comment..., Copy command text). **Colours...** and **Note colours...** are now **Change
  colours...**; Copy ... to memory is now **Copy command text**, **Copy snippet text** or **Copy target**; Exit
  application is now **Exit MDSHO**.
- Disabled buttons are pale, so they don't look clickable.
- The three dots of **More options** are never bold.
- **One click to mark or highlight**: a button's menu shows the mark colours in a row under **Mark**, and a note's
  text menu shows the highlight colours in a row under **Highlight selected text**, warm to cool. The empty first box
  removes the mark or the highlight; the current one is outlined.
- **Delete window** asks twice as before, but the second time **No** comes first, so a quick second click doesn't
  delete the window.

### Fixed

- Scrolling a note with a long highlight no longer lags: only the lines on screen are measured and drawn.
- MDSHO no longer closes when the sync folder disappears (a drive unplugged or a network share gone); it watches the
  folder again once it is back.
- Renaming this PC on the Sync page now reaches the other PCs.
- A panel deleted on another PC now closes on this one too, and clicking a button that moved away no longer shows an
  error.
- A check for changes while a sync runs is no longer lost, and a sync problem no longer starts a sync on every change.
- OneDrive now shows which account is connected.
- **Connect...** can't start a second sign-in while one waits, and its errors show in the footer.
- Sync writes a short line to the log for each sync and status change, to help find problems.
- Sync is much faster: items and shortcut files go in a few pack files instead of one file each, and Google Drive and
  OneDrive need one request per file. A first sync takes seconds instead of many minutes. Update every PC: the sync
  files have a new format, and a PC with an older version says so.

## [2.0.1]

### Changed

- A panel that comes from another PC opens in the middle of the main screen, like a new panel; several at once are
  shifted a little from each other. Database version stays 28.

## [2.0.0]

### Added

- **Sync** between your PCs through a folder they all reach (Google Drive or OneDrive for desktop, Dropbox, a network
  drive). Turn it on in Settings on the new **Sync** page. Panels, groups, buttons, notes, comments and snippets sync,
  with their text and colours; window places and each PC's settings stay on that PC. A backup is made first.
- When two PCs changed the same text, the newer one wins and the other goes into **Text history**, marked with the PC
  it came from. Open notes show changes at once; a note you're typing in is never changed under you.
- Database version 28: export your data before installing.

## [1.30.0]

### Changed

- Groundwork for syncing MDSHO between your PCs; nothing you see changes. Every panel and button gets a fixed ID, a
  record of its last change and an order key, deleted items are remembered, and exports and backups carry them.
  Database version 27: export your data before installing.

## [1.29.0]

### Added

- In the **Text size** and **Font** menus of notes, comments and snippets, pointing at a size or font shows it on the
  text at once. A click keeps it; closing the menu without a click puts the old one back.

### Changed

- The text size button and the three dots of **More options** are bold with solid icons, like the icons.

### Fixed

- The icons in the title bars of notes, comments, snippets, Run command and dialogs are sharp, not blurry.

## [1.28.0]

### Changed

- Notes, comments and snippets have more space around the text. A click anywhere in that space puts the cursor at the
  nearest spot of the text, so you no longer have to click right next to a letter.

## [1.27.0]

### Added

- **More options** in notes, comments and snippets has **Highlight whole words only** and **Highlight matching case
  only**. They change the grey highlights, the match count and a note's colours at once.

### Changed

- Each note, comment and snippet keeps its own **Highlight current line**, the two new choices and (comments and
  snippets) **Wrap text**. Before, current line was one choice for everything and comments wrapped like their panel.
  Your current choices are kept. Database version 26; exports and backups carry the choices.

## [1.26.2]

### Added

- In notes, comments and snippets, four clicks select all the text (two select a word, three a line).
- Select some text and every other place with the same text gets a soft grey highlight, also inside other words, so you
  can see if you already wrote it. Case doesn't matter, and it needs at least 2 letters. The title bar shows how many
  there are.
- Notes can keep words in colour: select a word, right-click and choose **Highlight** and one of five colours. Every
  place with that word gets the colour, also after you change the text. **Remove highlight** takes it off. The note's
  text stays plain, so copying, snippets and exports of the text don't change. Database version 25; exports and
  backups carry the highlights, and older exports import with none.
- A **More options** button (⋯) just left of Close opens a menu with every command of the title bar and the ones used
  less often: Text history, Wrap text, Highlight current line, Keep on top, Text size, Font, Note colours, Clear all
  highlights and Close. A
  right-click on the title bar or Alt+F opens it too. Comments and snippets get the items that apply to them.
- The line with the caret gets a faint shade (3% darker on a light background, 3% lighter on a dark one), also while
  the window isn't in use. **Highlight current line** in **More options** turns it off for every note, comment and
  snippet; exports carry the choice.

### Changed

- The Text history button of notes, comments and snippets made room for **More options** (⋯); Text history is now in
  its menu. Note colours moved there too, which leaves more room for the note's title.

## [1.25.0]

### Changed

- Prompts work with the keyboard like a Windows message box: the focus starts on the default button, the arrow keys move between the buttons, and Y, N, C or O (also with Alt) answers. The letter is underlined.
- Settings, Colours and About close with Esc. Enter is Apply in Settings and Colours.
- Each dialog opens with the focus on a useful control, and MDSHO's buttons show a clear focus ring in light and dark.
- In Settings, each group of options is one Tab stop; the arrow keys move and choose.
- A prompt from the tray gives the focus back to the window you were using.

## [1.24.0]

### Changed

- "Find MDSHO lost windows" is now "Bring MDSHO windows to this screen".
- "Find other lost windows" is now "Bring other windows to this screen" and moves every window of other apps, not only lost ones.
- Both are also in each panel's title menu, where "this screen" is the panel's screen. From the tray it is the main screen.

## [1.23.0]

### Changed

- A new button tooltip: grey labels ("Opens:", "Runs:", "Double-click to paste:"), no button name, note and snippet lines cut to one row, "… N more lines" past 10 lines, and the comment last after a grey "Comment:".

## [1.22.2]

### Changed

- The text history menu shows the time to the second and up to 40 characters of the first line: "…" when the line is cut, "↵" when more lines follow.

## [1.22.1]

### Fixed

- Picking an earlier text no longer drops the oldest one or moves the others: you can step through them all.

## [1.22.0]

### Added

- Text history keeps up to 10 earlier texts (set 0 to 50 in Settings, on the General page; 0 turns it off).
- Clear history at the bottom of the text history menu.

### Changed

- The text history also keeps a copy when you leave a window after changing it.
- The menu shows when each text was kept: Today, Yesterday or the date.
- A copied button starts with no history.
- Database version 24: the text history moves to its own table (backed up first). Older exports and backups import their two earlier texts. Export your data before installing if you may want to go back to an older version.

## [1.21.1]

### Fixed

- Snippets keep their text size.

### Changed

- Database version 23: snippet text sizes (backed up first). Older exports and backups import with 12 pt. Export your data before installing if you may want to go back to an older version.

## [1.21.0]

### Added

- Comments have the Text size and Font buttons, like notes. Each comment keeps its own font and size.
- Text history: the clock button in notes, comments and snippets lists the two earlier versions of the text, with when each was kept. Pick one to put it back; the text you had becomes Before, so you can undo it.

### Changed

- Comments and snippets save by themselves while you type and when you close them, like notes. They have no OK button any more; Ctrl+Enter closes.
- Comments start in Courier New at 12 pt.
- The size label in the middle of the title bar is gone; the Text size button shows the size.
- Edit snippet opens next to the panel, like Comment.
- In the Run command Examples, each group is a "+" header and starts closed. Click it, or press Enter or Space, to open it.
- Note windows are at least 460 wide; Comment windows and the snippet editor at least 420.
- Autumn: Halloween has a 50% see-through body (it was 60%). Panels keep the colours they have.
- Database version 22: comment fonts and sizes and the text history (backed up first). Older exports and backups import with the defaults. Export your data before installing if you may want to go back to an older version.

## [1.20.2]

### Changed

- Text sizes are the same as in Word, 8 to 72 pt; Ctrl + mouse wheel steps through them.
- Database version 21: note text sizes are saved in whole points (backed up first). Older exports and backups convert their sizes when imported. Export your data before installing if you may want to go back to an older version.

## [1.20.1]

### Added

- Verdana and Calibri in the font menu of notes and snippets, under From Windows.
- A Text size button in the title bar of notes and the snippet editor, left of the font button. It shows the size in points and opens a menu of sizes from 7.5 to 36 pt, plus Default (12 pt).

### Changed

- New notes and the snippet editor start at 12 pt. Other notes keep the size saved with them.
- Notes and the snippet editor no longer show the size label in the title bar; the Text size button shows the size.

### Fixed

- Clicking a shortcut whose file or folder is gone shows a message again.

## [1.20.0]

### Added

- A font button in the title bar of note windows and the snippet editor, with its own icon (MDSHOFont 1.21). Its menu lists Courier New, Consolas and Arial from Windows, and JetBrains Mono, Source Code Pro, IBM Plex Mono, Latin Modern Roman and Latin Modern Mono that come with MDSHO. Each name shows in its own font.
- Each note and snippet keeps its own font. The font applies and saves as soon as you pick it.
- While you change the text size, the title bar shows it in points, for example "10.5 pt". It fades after 2 seconds.
- Database version 20: the buttons table gets `TextFont` (backed up first). Notes and snippets start in Courier New. Copies, exports and backups carry the font; older exports import with Courier New.

### Changed

- Notes and snippets use Courier New until you pick another font.
- The Arguments box of the Run Command window uses Courier New.

## [1.19.2]

### Added

- Snippets: a button with a name and a text. Click in a text field, then double-click the snippet to paste its text. MDSHO puts your clipboard back afterwards.
- Copy snippet to memory, Set name the same as value and Edit snippet... in a snippet's menu.
- New snippet in the panel menu and in a group's menu.
- Database version 19: the buttons table gets `IsSnippet` and `SnippetText` (backed up first). Exports and backups carry them; older exports still import.

### Changed

- The suggested export file name has the PC name, like backups: `MDSHO-export-<PC>-yyyy-MM-dd-HHmm.zip`.
- Snippet buttons have their own icon (MDSHOFont 1.20).
- Autumn: Halloween, the colours of new panels, has a 60% black body (was 80%). Panels that already have the old colours keep them.
- Enter no longer pastes a snippet; double-click it.
- All messages use one MDSHO dialog: the same look, an Info or Warning icon, and black text (no red, no Windows message boxes). They follow the Window theme; before your data opens (MDSHO already running, database recovery) they follow Windows' light or dark mode. A message from a panel follows that panel's Solid icons setting.

### Fixed

- Renaming a button no longer brings the clones of its panel on other screens in front of other windows; they keep showing the name.
- Closing Windows' Problem with Shortcut box no longer shows a second, confusing message; common open errors use plain words.

## [1.18.0]

### Added

- Rename like in Explorer: click a selected button, the panel title, or a note or run command title, then click it again slowly. Off for buttons in panels set to open with a single click.

### Changed

- A double click on a note or run command title now maximises the window, like the rest of the title bar, instead of renaming it.

## [1.17.3]

### Fixed

- When a shortcut or run command can't open, MDSHO shows a short reason from Windows, not an error code or technical details. The details go to the log.
- An error caught in the background no longer closes MDSHO. It is logged and shown as usual.
- Deleting a button whose file is in use no longer shows an error. The file is deleted at the next start.
- At start, MDSHO deletes shortcut files that no button uses.

### Changed

- Import accepts only .lnk and .url shortcut files. A file with any other type, such as .exe, is not imported.
- Only the 5 newest backups made before an import are kept.
- The app package is marked as tested on Windows 11 24H2 and no longer declares lock screen badges, which MDSHO never used.

## [1.17.2]

### Fixed

- If MDSHO can't open your data at start, it now offers to restore the latest backup, start with empty data, or exit. Your old data file is kept.
- An import that fails now puts your shortcut files back, so nothing is lost. Before, a failed import could delete shortcut files.
- Deleting a note, or the group or panel it is in, closes its open note window, so nothing is typed into a note that is gone.
- A note that can't be saved is tried again when you type more and when you close it. Closing asks before the text is lost.
- At exit, every open note is saved even if one fails. MDSHO says which notes could not be saved and asks before it exits.

## [1.17.1]

### Changed

- A link dropped from a browser is named after the page or link title.

## [1.17.0]

### Added

- Panel menus show the keyboard shortcut of Rename, Cut, Copy, Paste and Delete.

## [1.16.0]

### Added

- **Note text size**: in a note or comment window, Ctrl + mouse wheel makes the text bigger or smaller. Notes keep their size; the text starts at 12, as before.
- **Export and import keep note windows**: exports and backups now carry where each note window was, its size, and whether it was open, pinned or wrapped. After an import, open notes come back where they were. Older export files still import.
- **Export and import keep your settings**: the default colours, the window theme, the Bring panels to front shortcut and Remember places for each screen setup. Import with Replace sets them and forgets the places saved for each screen setup, so you see the imported places.

### Changed

- The database moves to version 18. Export your data before installing if you want to be able to go back.

## [1.15.2]

### Added

- **Colour presets**: the Colours window of a panel or a note has 12 ready-made colour sets, three for each season, such as Winter: Frost and Summer: Ocean. Click one to try it, then Apply to keep it.

### Changed

- New panels now start with the Autumn: Halloween colours: a solid black title bar and an 80% black body.

## [1.14.3]

### Added

- **Copy command to memory** in a run command's menu copies the command as its tooltip shows it.

## [1.14.2]

### Added

- **Run command Examples**: new Git and Docker groups with everyday commands, such as git status, git pull and docker ps.
- Double-click the MDSHO icon at the top left of a panel to open About.

### Changed

- **Settings** is wider, so its pages have more room.
- Updated globe icon for web links.

## [1.14.1]

### Added

- **About** shows how MDSHO was installed after the version: Microsoft Store or Sideload.

## [1.14.0]

### Added

- **Support MDSHO**: a link in About and in the panel menu if you'd like to support its development.

## [1.13.0]

### Added

- **Review prompt**: after two weeks of use, MDSHO asks once whether you'd like to rate it in the Microsoft Store (Store
  installs only, at most twice). On Store installs, Rate opens the Store's rating dialog inside MDSHO.

## [1.12.3]

### Added

- **Automatic backups**: MDSHO backs up your data every day it changes, when you exit MDSHO after a change, and always
  before a database upgrade, to an `mdsho-backups` folder in your user folder, or a folder you choose. See Settings >
  Backups.

### Changed

- **Settings** is tidier: one button style, even spacing and short hints under each setting.

### Docs

- **How-to pages** in the docs for common tasks.

## [1.11.0]

### Changed

- **Settings** has pages on the left: Appearance, General, Keyboard and Screens. It opens on the page you used last.

## [1.10.1]

### Added

- **Window theme** in Settings: Same as Windows, Light or Dark. It changes MDSHO's own windows, comments and menus,
  and you see it as you choose. Panels and notes keep their own colours.

## [1.9.0]

### Changed

- **Group values**: a group name can hold up to 9 values, such as `Prod {SRV01} {user=admin}`. Run commands in the group
  use them as `{=1}`, `{=2}` or by name as `{=user}`. The Run command window lists the group's values; click one to
  insert it.
- `{}` is replaced by `{=1}` and is no longer filled in. Old commands that use `{}` show an error until they are
  edited, and they don't run.
- Mistakes in group values show as errors in the Run command window, in the button's tooltip, and when you run the
  command.

## [1.8.0]

### Added

- **Getting started**: on a new install, the first panel has a group with a sample note, shortcut, run command and web
  link, and a welcome note opens. Delete the group when you are done.

## [1.7.1]

### Added

- **Places per screen setup**: MDSHO remembers where your panels, clones and open notes are for each set of connected
  screens. When you connect or disconnect a screen, they move back to where they were last time with those screens.
  With screens MDSHO hasn't seen before, they stay where Windows put them, and any that are off screen are moved onto
  one. Docked panels stay docked.
- **Screen setups** in the tray menu: lists the screen setups MDSHO knows, newest first, with a tick on the current one.
  **Put panels back for this setup** moves everything to its saved place, and **Forget the other setups** deletes the
  rest. MDSHO keeps the 10 most recently used setups.
- **Remember places for each screen setup** in Settings (on at first). Turn it off to stop the moves.

### Changed

- Database version 17: new tables for the screen setups and their places (backed up first). They stay on this PC and
  aren't exported.

## [1.6.1]

### Added

- **Bring panels to front**: press **Ctrl+Shift+Alt+M** anywhere to bring all panels to the front, with the keyboard
  focus on the first one. Press it again, or Esc, to send them back. Opening a button also sends them back.
- **Keyboard shortcut** in Settings: click the box and press a new shortcut, or use **Default** or **Off**. If another
  app already uses the shortcut, MDSHO says so.
- **Bring panels to front** as the first item in the tray menu.

### Changed

- Database version 16: a new table for app settings that stay on this PC (backed up first).

## [1.5.10] - 2026-11-14

### Added

- **Find other lost windows** in the tray menu: moves every window of another app whose title bar can't be reached on
  any screen (for example one that opened on a screen that is no longer connected) to the screen with the mouse
  pointer, keeping its size unless it is bigger than that screen, then says how many windows moved. Minimized windows,
  windows on other virtual desktops and MDSHO's own windows are left alone; windows that Windows doesn't let MDSHO move
  (for example apps running as administrator) are counted as skipped.

- **Comments** on buttons and groups: right-click → **Comment...** opens the Comment window to write a comment of
  several lines. OK in its title bar (left of X, greyed out while nothing changed) or Ctrl+Enter saves and closes;
  the X button or Esc close without saving. The title bar buttons' tooltips name their shortcuts. The Comment window is
  small (300 by 150 pixels) and opens beside its panel, 20 pixels away (on the right when there is room, otherwise on
  the left), with its title level with the button; with no room on either side it opens in the middle of the screen. The comment shows in the
  button's tooltip below the target or command line, cut after 10 lines, and a comment icon after the name (the same
  size as the other icons) shows which buttons have one. A comment of only spaces counts as none. The Comment window looks like the Note window.
- **Note buttons**, a third kind of button next to shortcuts and run commands: **New note** (right-click empty space or
  a group) creates one and opens the Note window. Opening a note (double-click, or single click when that is set) opens
  the Note window to read and edit its text (several notes can be open side by side; the text fills the window and scrolls sideways instead of wrapping, with each scroll bar shown only when it is needed); its tooltip shows the first 10 lines. Note windows remember their place, size and state: notes that were open come back
  where they were after MDSHO or Windows restarts (unsaved typing is saved at exit), a note opens again where it was last,
  and a place that is off every screen moves to the middle of the main screen. The Note window has pin (keep on top of
  other apps, off for new notes and remembered per note; a thumbtack pointing left, or down while on top) and close in its title bar and no bottom bar. A note saves
  itself half a second after you stop typing and when its window closes (X or Esc), so it needs no Save button.
  The colours button (brush) in its title bar opens **Note colours**: the Colours window with the five colours
  (border, title background, title text, background, text), the palette, **Default colours**, **Set as default** and Apply. It opens beside
  the note, 20 pixels away: on the right when there is room, otherwise on the left. The note's window
  follows the colours live; they are saved on Apply and kept with the note (exported, imported and copied with it). A note's right-click menu has **Edit
  note...**. Notes can be renamed, marked, moved, copied, exported and imported like other buttons, and need no shortcut file. They use the new note icon on
  the button, in the Note window and in the menu. The Note and Comment windows show just the button's name as their title.
- **Colours window for panels**: a new brush button in a panel's title bar (and its clones'), right of the Settings gear,
  opens **Window colours**: the five colours and the palette, which used to be in the Settings window, in the same window
  that notes use for their colours. The Settings window keeps Icons appearance and Other, and is smaller (380 pixels
  wide, as tall as its content; its title is "Settings: " and the panel's title). Both open 20 pixels beside the panel:
  on its right when there is room, otherwise on its left (they used to touch the panel's right edge).
- **Default colours** in the Colours window: puts the five colours back to the defaults (for a panel at first black
  border, see-through black background, white text). Apply saves the colours, and closing without Apply puts the old
  ones back.
- **Set as default** in the Colours window, next to Default colours: saves the colours on screen as the defaults, at
  once: from a panel's Colours window for panels, from a note's for notes. Saved defaults are what Default colours puts
  back and what new panels and new notes start with; existing panels and notes keep their colours. They stay on this
  PC (not in exports).
- **Wrap text** in the Note and Comment windows: a button in the title bar (right of the colours brush in the Note
  window, left of OK in the Comment window) wraps long lines at the window's edge instead of scrolling sideways. It is
  shaded while on and off at first. Each note remembers it with its window; the Comment windows opened from a panel
  share it, and it is kept with the panel (exported and imported with it).
- **Note buttons show and hide their note**: opening a note button again (click or double click, as the panel is set,
  or Enter) closes its Note window, saving the text. A minimized Note window is brought back instead. **Edit note...**
  always opens it.
- **Double and triple click** in the Note and Comment windows: a double click selects the word without the space after
  it, a triple click selects the whole paragraph (without its line break).

- **Rename a note in its Note window**: double-click the note's title (its tooltip says so) to edit it in place;
  Enter or clicking away saves, Esc keeps the old name. Dragging the title still moves the window, and a double click
  elsewhere on the title bar still maximises and restores. Rename in the right-click menu and F2 still rename the note
  on its button in the panel, like any other button.
- **Rename a run command in its Run command window**: the window's title is now the command's name (was "Run
  command"); double-click it to edit it in place, the same way as a note. Enter or clicking away keeps the new name,
  Esc the old one; **Save** writes it and **Cancel** throws it away with the other changes. Rename in the right-click
  menu and F2 still rename the command on its button in the panel. A run command's right-click menu no longer has "Set
  name the same as target" or "Copy target to memory", and its "Set run command..." is now **Edit run command...**.
- **Show version in title**, under Other in a panel's Settings (on at first, shared by the panel and its clones):
  shows the MDSHO version after the panel's title, for example "MDSHO v1.5.10". Closing Settings without Apply puts the
  setting back. Sideload test builds show their build number as a 4th part (for example "v1.5.10.7"); Store builds show
  three parts.
- Database version 13: the windows table gets `ShowVersionInTitle` (backed up first, on for every panel). Exports
  carry it; older exports import with it on.
- Database version 14: drops `ReserveDockedSpace` from the windows table (backed up first). Version 12 added it for
  "Reserve screen space when docked", which only test builds had and which was removed again: Windows lays out the
  desktop icons again every time a reserved strip changes. Exports no longer carry it; older exports that have it still
  import.
- Database version 15: a new `DefaultColors` table for the colours saved with **Set as default** (backed up first;
  empty at first).

### Changed

- **New group**, **New command** and **New note** in the right-click menus show the icon of the button they make (the
  group, run and note icons) instead of a plus. **New window** keeps the plus.
- The Run command window has no maximise button any more: double-click its title bar to maximise or restore it.
- The Note, Comment, Run command, Examples, Settings (and Note colours), About and Error windows have rounded corners
  on Windows 10 too, drawn the way the panels draw theirs, square while maximised. Their border now shows on Windows 11
  as well, so a note's border colour can be seen. Settings, About and Error have MDSHO's own title bar for it (icon,
  title and close). These windows have no Windows shadow any more, like the panels.
- The icon font is now MDSHOFont 1.17, with new comment, note, thumbtack, ok and wrap text icons and a redrawn globe (web links).
- The Comment window has no bottom bar any more: Save, Cancel and the hint line gave way to OK in the title bar.
- Notes save themselves: the Note window has no Save button any more. The text is saved half a second after you stop
  typing and when the window closes, so closing a note (X or Esc) no longer throws away what you typed.
- Panels have no bottom bar any more: the Settings button (gear) moved to the title bar, just left of Dock left, and
  the button list uses the freed 32 pixels. The unused PRO badge and its trial code are gone.
- Thin scroll bars in every window, as in Windows 11: a 3 pixel line that widens to 8 pixels when the mouse is over it,
  with no arrow buttons. They take a thin 12 pixel strip of their own (instead of 17), so the text never goes under
  them, and use the colour of the text (a panel's text colour, a note's text colour).
- The tray menu item **Find Windows** is now called **Find MDSHO lost windows**; it works as before.
- The Settings window has tighter, even margins: every outer margin of the content and of the Apply bar equals the
  Apply button height, and the window is 537 pixels high (was 560). The Run command window follows the same rule: every
  outer margin of its fields and of its bottom bar equals the button height, and the About and error windows use the
  same 26 px around their content. The About window opens tall enough to show every third-party notice without
  scrolling (never taller than the screen) and can be resized; a smaller window scrolls the notices.
- The Examples list of the Run command window has the same look as the Note window, shows what an example does and the
  command it runs when you hover it (instead of below the list), and opens centred on the Run command window at 80 % of
  its size.
- Menus, buttons, labels and window titles use sentence case, as in Windows 11: only the first word and names start
  with a capital letter ("New window", "Edit run command...", "Single click to open", "Run command"). New groups and
  run commands are named "New group" and "New command"; existing buttons keep their names.
- Database version 6: the buttons' unused `Notes` column is renamed to `Comment`, for the new button comments. The
  database is backed up first, as with every upgrade. Exports now call the field `comment`; exports from older versions
  still import. The windows' `Notes` column is unchanged.
- Database version 7: the buttons table gets `IsNote` and `NoteText` for note buttons (backed up first). Exports carry
  them; exports from older versions still import, as normal buttons.
- Database version 8: a new `NoteWindows` table keeps the place, size and state of each note window and whether it was
  open (backed up first). Database version 9 adds whether a note window stays on top (`IsTopmost`).
- Database version 10: the buttons table gets the five colours of a note's window (empty = the default colours); exports
  carry them, and older exports import with the default colours.

### Fixed

- Renaming a button now updates the title of its open Note or Comment window straight away (it used to show the old
  name until the window was closed and opened again).

## [1.1.5]

First public version of the source code, published under GPLv3 with a commercial license available.
This is the baseline for all future changes; earlier history is not recorded here.
