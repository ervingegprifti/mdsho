# Changelog

All notable changes to MDSHO are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
The MSIX package version uses four parts (`Major.Minor.Patch.0`); the fourth part is reserved by the Microsoft Store.

## [2.11.0]

### Added

- **Duplicate** in the right-click menu of a button or group puts a copy right below it. Ctrl+D does the same. It works in clones too.
- Web addresses in notes are now links: hold Ctrl and click one to open it in your browser. Right-click it for **Open link** and **Copy link**.

## [2.10.0]

### Changed

- MDSHO no longer checks by itself whether the files and folders of your buttons still exist. When you click a button that can't be found, it gets the warning icon and keeps it until a later click works.

### Fixed

- A window offering to install Windows Subsystem for Linux no longer opens when a button points to a Linux folder. On a PC without that Linux, clicking the button shows a short message.
- Sync no longer waits a long time for buttons that open a network folder which can't be reached.

## [2.9.1]

### Changed

- A blurred name is now about as long as the real name, with its capitals and spaces in the same places. The letters under the blur are made up, so nobody can read the name from it.

## [2.9.0]

### Added

- Select a block of text in a note: turn **Wrap text** off, hold Alt and drag. Or hold Alt+Shift and press the arrow keys.
- What you type goes on every line of the block. You can also delete, copy, cut and paste a block.
- **Text history** shows each earlier text while you point at its date. Click to put it back; move away and nothing changes.

### Changed

- The **Text history** menu is shorter: it shows only the date and time, and the PC a text came from.

## [2.8.1]

### Changed

- **Exit MDSHO** is much faster: your panels and notes go away at once. If MDSHO still has something to finish, a small window says what it is doing.
- With **Keep my backups here too**, the backup made when you exit is copied to your sync place the next time MDSHO starts, so you don't wait for it.

### Fixed

- MDSHO no longer looks frozen while it closes, even when your sync folder or cloud drive is slow.
- If you start MDSHO again while it is still closing, it waits a moment and then opens.

## [2.8.0]

### Added

- Hide names when someone looks at your screen: right-click a button, a group or a panel's title and choose **Blur**. A blurred group or panel hides every name in it. **Unblur** shows them again.
- **Blur** under **All panels** in a panel's title menu hides all names at once.
- Blurred buttons work as before. Windows and messages leave a blurred name out too. This only covers the screen: exports and backups still hold the real names.

## [2.7.1]

### Changed

- **Redacted words** stays in front until you close it, so you always know which note it belongs to.
- The **✕** at the top of the list removes all the words. It asks first.

## [2.7.0]

### Added

- Hide words in a note: select a word, right-click and choose **Redact selected text**. A bar covers it everywhere in that note. This only covers the screen: Copy still gives the real words.
- **Show redacted words** in the note's **More options** shows them for a while. They are covered again when you go to another window.
- **Redacted words...** lists a note's hidden words, to add or remove them.

### Fixed

- A note that is open now also shows the colours you gave its words on another PC.

## [2.6.2]

### Changed

- The **What's new** list is easier to read: small updates are grouped together.

## [2.6.1]

### Changed

- The **What's new** list stays in front until you close it.

## [2.6.0]

### Added

- **What's new** shows what changed after an update. Open it any time from the MDSHO menu.

## [2.5.3]

### Fixed

- Typing and selecting text in a note no longer stalls for a moment while sync runs.

## [2.5.2]

### Added

- Already rated MDSHO in the Store? Click **I already rated** in the **Enjoying MDSHO?** prompt and it stops asking.

## [2.5.1]

### Fixed

- The run command window no longer jumps when you tick an option or set the folder.

## [2.5.0]

### Added

- Run commands can hide the console window (the black text window): tick **Hide the console window** in the run
  command window.

## [2.4.0]

### Added

- Notes can have a comment, like other buttons: right-click a note and choose **Comment...** to write it.

## [2.3.1]

### Changed

- The **Test** button in the hotkey window sends the keys at once, not after 3 seconds.

### Fixed

- Button text in MDSHO's windows is no longer cut off at the bottom.
- In the hotkey window, the **Keys** box is now as high as the button next to it.

## [2.3.0]

### Added

- **New hotkey** makes a button that presses keys, such as Alt+O, in an app you choose. Double-click it: the app comes to
  the front and gets the keys. If the app is closed, MDSHO tells you, or starts it if you chose that.

## [2.2.32]

### Changed

- A clone panel shows a clone icon in its title bar instead of the word "(Clone)".

## [2.2.31]

### Added

- Press Ctrl+D in a note, comment or snippet to repeat the line you are on, or the selected text.

## [2.2.30]

### Fixed

- With **Wrap text** off, long lines in a note no longer end at a different place when the scroll bar shows.

## [2.2.29]

### Fixed

- In a note, the last letters of a line no longer hide under the scroll bar.

## [2.2.28]

### Fixed

- Resizing a note with a picture no longer freezes the screen.

## [2.2.27]

### Fixed

- When you click in a note, you can see at once where you will type.
- Resizing a note with pictures no longer freezes for a moment.

## [2.2.26]

### Fixed

- Clicking a button with a long name no longer moves the panel's content sideways.

## [2.2.25]

### Fixed

- **Bring panels to this screen** also brings your open notes, comments and snippets.

## [2.2.24]

### Fixed

- Typing in a note, comment or snippet no longer pauses now and then while sync runs.
- Clicking in the empty space beside a line of text now puts you on that line.

## [2.2.23]

### Added

- Paste pictures into a note: screenshots, copied pictures and picture files. Backups and sync include them. Update MDSHO
  on all your PCs: one with an older MDSHO stops syncing once a synced note has a picture.

## [2.2.22]

### Fixed

- With paragraph marks on, the ¶ at the end of a note's longest line is no longer cut off.

## [2.2.21]

### Changed

- Big notes open and scroll much faster.

## [2.2.20]

### Fixed

- The **Tab** key works in notes, comments and snippets (**Ctrl+Tab** moves to the next control), and tabs you paste stay
  tabs.

## [2.2.19]

### Added

- The **Show paragraph marks** button (¶) in a note's title bar shows the spaces, the tabs and where each line ends. It is
  off at first, and each note remembers its own choice.

### Changed

- The **Midnight** colours have a lighter title bar, also in notes that already use them.

## [2.2.18]

### Changed

- Buttons in MDSHO's windows have a new look: the main button is black in the Light theme and white in Dark, the others
  have a thin border.
- Tooltips are dark with white text and rounded corners, and long ones use more than one line.
- The bottom part of MDSHO's windows has the same colour as the rest of the window.

## [2.2.17]

### Added

- The **Wrap text** button in the run command window shows long commands on several lines. It is off at first, and each run
  command remembers its own choice.

### Changed

- **Will run as** now shows a long command on one line that you can scroll sideways, unless **Wrap text** is on.

## [2.2.16]

### Added

- The list of backups in **Restore** has a **Reason** column that says why each backup was made.
- MDSHO makes a backup the first time you start each new version.

### Changed

- In the **Restore** list, **PC** is now called **Who**, and the window is bigger so everything fits.
- **Backups to keep** now counts every backup of this PC, whatever its reason.

## [2.2.15]

### Added

- The **Keep on top** pin in a panel's title bar keeps that panel above your other windows. Each panel and clone remembers
  its own choice, on this PC only.

### Changed

- In every MDSHO window, the button that Enter presses now stands out from the others.
- Yes/No questions start on **No**, so pressing Enter by accident changes nothing.
- The title bar buttons of a panel change colour when you point at them or press them.
- The bottom part of messages has the same colour as their title bar in the Light theme.
- Comments and snippets also shake when you click behind them.
- The times in the sync dot's tooltip are right when you point at it.

### Fixed

- MDSHO no longer stops reacting to clicks when a panel closes while one of its windows is open. What you were typing is
  saved, or you can copy it.
- Adding or removing a highlight in a note no longer removes highlights made with a newer MDSHO.

## [2.2.14]

### Added

- The list of backups in **Settings** > **Backups** > **Restore...** shows how big each backup is.

## [2.2.13]

### Changed

- When you right-click selected text in a note, the highlight colours come first, then Cut, Copy and Paste.

## [2.2.12]

### Added

- **Restart MDSHO** in the panel menu and the tray menu closes MDSHO and opens it again, after asking.

## [2.2.11]

### Added

- When a window must be closed first, it shakes if you click another MDSHO window behind it.

## [2.2.10]

### Fixed

- Panels no longer stop reacting to clicks when another PC deletes a panel while its settings or colours are open.

## [2.2.9]

### Added

- A new highlight colour for notes: **Galazio**, a light blue-green.

### Changed

- The colours under **Mark** go from warm to cold, with white and black last. Cyan is now **Galazio**.

## [2.2.7]

### Changed

- The sync dot is always in a panel's title bar: hollow when sync is off, full when it is on, fading while it syncs and
  orange when something is wrong. Click it to open the sync settings.

## [2.2.6]

### Changed

- The sync dot has the colour of the panel's title, so the two go together. It is still orange when something is wrong.

## [2.2.5]

### Added

- **Sync with Google Drive or OneDrive** without installing their apps: in **Settings** > **Sync**, choose one under
  **Sync through**, click **Connect...** and sign in. MDSHO sees only its own files there. Use the same choice on every PC.
- The **sync dot** beside a panel's title shows when MDSHO is syncing, and turns orange when something is wrong. Point at
  it to read more, or click it to open the sync settings.
- **Keep my backups here too** on the Sync page also saves your backups in the place you sync with, so any of your PCs can
  restore them.
- **Restore...** in **Settings** > **Backups** lists all your backups by date and PC. **Browse...** opens any other backup
  file.
- **Settings...** is in the tray menu.
- **Set name the same as value** gives a run command button its command as its name.
- A new highlight colour for notes: purple.

### Changed

- **Update MDSHO on every PC you sync:** a PC with an older version can't sync with this one, and tells you so.
- Settings are saved as soon as you change them. There is no **Apply** button any more.
- Settings has four pages: **General**, **Appearance**, **Backups** and **Sync**, with clearer names. Point at an (i) to
  read more about a setting.
- **Icons**, **Open buttons with one click instead of two** and **Show app version in title** now count for every panel on
  this PC. The choices of your first panel are kept.
- Sync runs by itself soon after something changes. If it can't reach the place you sync with, it tries again later.
- The Sync page is simpler: one button to connect or disconnect, and MDSHO starts syncing as soon as it can.
- A big sync shows how far it is and how much time is left.
- **Export...** and **Restore...** (before: **Import data**) are now in **Settings** > **Backups**, not in the menus.
- **More options** (•••) at the end of a panel's title bar opens the panel's menu; Alt+F does too. **Clone to all screens**
  is now in that menu.
- All menus have a new order: the items you use most come first, and Delete or Exit last. MDSHO's windows on the desktop are
  now called panels, and some items have clearer names, such as **Change colours...** and **Copy command text**.
- Buttons you can't use at the moment look pale.
- Mark a button or highlight text in a note with one click: the colours are now right in the menu. The empty box removes the
  colour.
- When you delete a panel, the second question has **No** first, so a quick second click doesn't delete it.

### Fixed

- Scrolling a note with a long highlight no longer lags.
- MDSHO no longer closes when the folder you sync with disappears, for example when a drive is unplugged.
- A new name for this PC on the Sync page now shows on your other PCs.
- A panel deleted on another PC now closes on this one too.
- Clicking a button that was moved on another PC no longer shows an error.
- Changes made while a sync runs are no longer missed.
- The Sync page shows which OneDrive account is connected.
- You can no longer start signing in twice by clicking **Connect...** again.
- Sync is much faster: the first one takes seconds instead of many minutes.

## [2.0.1]

### Changed

- A panel that comes from another PC opens in the middle of the main screen. Several at once don't cover each other.

## [2.0.0]

### Added

- **Sync** keeps your panels, buttons, notes, comments and snippets the same on all your PCs, through a folder they can all
  reach, such as OneDrive or Dropbox. Turn it on in **Settings** > **Sync**. Where panels are on the screen, and each PC's
  settings, stay on that PC. MDSHO makes a backup first.
- If you change the same text on two PCs, the newer text stays and the other one goes to **Text history**. MDSHO never
  changes a note while you type in it.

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
