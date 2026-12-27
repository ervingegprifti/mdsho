---
title: Sync your PCs
permalink: /how-to/sync/
---

[MDSHO](../index.md) › How-to

# Sync your PCs

This page helps you keep the same panels, buttons and notes on your home PC, your work PC and your laptop.

MDSHO syncs through one of these, the same on every PC:

- **Folder**: a folder all your PCs reach, for example a Google Drive or OneDrive for desktop folder, Dropbox or a
  network drive. Nothing goes to any other server.
- **Google Drive** (from 2.1.0): MDSHO talks to Google Drive itself, no Google app needed.
- **OneDrive** (from 2.1.0): MDSHO talks to OneDrive itself with a personal Microsoft account.

A sync is one kind everywhere. If a PC set to OneDrive finds a place used by a folder sync (or the other way round), it
says so and reads and changes nothing there.

## What syncs

- Panels, groups, buttons, notes, comments and snippets, with their text and colours.
- Their order, moves between panels and groups, and deletes.

Window places and pins (**Keep on top**), which names are blurred, the default colours and all of each PC's settings (window theme, keyboard shortcut, screen setups,
backups, text history) stay on that PC.

## Turn it on

1. Open a panel's **Settings** and choose **Sync**. The page is called **Sync shortcuts between PCs**.
2. Tick **Keep this PC's shortcuts in sync with my other PCs**. Until then, the rest of the page is grey.
3. Under **Sync through**, choose **OneDrive** (the first choice), **Google Drive** or **Folder**.
   - OneDrive or Google Drive: click **Connect...**, sign in in your browser and allow MDSHO. The page then says you can
     close the tab. Settings shows **Connected:** and the account (its email, or for OneDrive the account's name).
     Use the same account on each PC.
   - Folder: click **...** and pick the folder, for example `G:\My Drive\MDSHO Sync`. Pick the same folder on each PC.
4. Check **This PC's name**. Your other PCs show it, and so does Text history. It's saved when you leave the box.

Sync starts as soon as the place is ready: right after Connect, or right after you pick the folder. There is no Apply.
To keep this PC's backups in the sync place too, tick **Keep my backups here too**. Point at the (i) next to a setting
to see what it does.

Choosing another **Sync through** while syncing asks first, then moves this PC there.

MDSHO makes a backup of this PC first, in your backup folder (`MDSHO-backup-<PC>-before-sync-....zip`), and says so
once at the bottom of the window. It counts toward the backups to keep, like the others. **Restore...** on the Backups page puts it back.

Then this PC's panels go to the folder and the other PCs' panels come in. Nothing is matched by name: if you made the
same panel on two PCs, it shows twice. Delete the double once; the delete syncs.

## When it syncs

Sync runs when something changes; while nothing changes, it does nothing.

- When MDSHO starts.
- About 2 seconds after you change something. More changes in those seconds wait for the last one.
- With **Folder**: when another PC writes to the sync folder.
- With **Google Drive** or **OneDrive**, which can't tell MDSHO about changes: MDSHO checks for news from your other
  PCs when it starts, when the PC wakes from sleep, when you unlock Windows and when you bring the panels to front. The
  check is small: when nothing is new, nothing is downloaded.
- When you exit MDSHO, if you have changes it hasn't sent yet. Your panels and notes go away at once; if sending takes
  more than a second, a small **Closing MDSHO...** window shows until it is done. If the changes can't be sent within
  about 5 seconds (a cloud drive offline, a network drive asleep), MDSHO closes anyway and they go the next time it
  starts.
- When you click **Sync now**.

Changes from your other PCs show at once in open panels and in open notes, comments and snippets. A panel that comes
from another PC opens in the middle of your main screen; move it where you want it, and it stays there.

## When two PCs changed the same thing

The newer change wins. If both PCs changed the same text (a note, a snippet or a comment) while apart, the newer text
wins and the other one goes into **Text history**, marked with the PC it came from.

The redacted words of a note are kept from both PCs, so nothing gets uncovered by mistake. If you removed a word on one
PC and changed the note on the other before they synced, the word is covered again: remove it once more. A PC with an
MDSHO older than 2.7.0 shows the words without bars, so update MDSHO on every PC.

[Blurred names](look.md#blur-names) are blurred on this PC only. A blurred button that another PC moves to another
place stays blurred here.

An open note, comment or snippet shows the other PC's text at once, as long as you typed nothing since it was last
saved; the text it had goes into Text history. While you are typing in it, it is never changed under you: the change
from the other PC waits until your typing is saved, then the rules above decide.

If a PC deleted a group while another PC added a button to it, the button goes to the top of its panel. If a PC
deleted a panel while another PC added a button to it, the panel comes back.

When a panel goes away while one of its windows is open on this PC (Settings, Run command, a comment), that window closes
too. If something you typed there can't be saved, MDSHO tells you and **Copy text** keeps it.

## The status line

The status sits right after **Sync now**:

- **Shortcuts synced today at 18:41.** All is well.
- **Syncing...** with moving dots, for a normal sync of a few changes.
- **Syncing 42%, about 1 minute left.** for a big sync (the first one of a PC, or many changes). A thin bar shows
  under **Sync now**, with "84 of 200 items" under it, until the sync is done.
- **Can't sync. Shortcuts last synced today at 18:40.** Something is wrong; the red text at the bottom of the window says what:
  - The sync folder can't be reached: the drive isn't there, for example Google Drive for desktop isn't running.
  - Google Drive (or OneDrive) can't be reached: no connection, or this PC was signed out. Click **Connect...** again.
  - The sync folder is used by another kind of sync: choose the same **Sync through** on every PC.

  Your changes are kept and sync later; MDSHO tries again after half a minute, then less and less often (at least
  every 15 minutes) until it works.
- **Shortcuts synced today at 18:41, but not with Work PC.** Work PC has a newer MDSHO: update this PC to sync with it.

The table above it lists your other PCs, when they last synced and their MDSHO version.

## The sync dot on the panels

You don't need Settings open to see sync. Each panel's title bar shows a small dot just after the title:

- **A hollow circle**: sync is off. Click it to open **Settings > Sync** and set it up.
- **A plain dot**: sync is on and up to date. Click it to open **Settings > Sync**.
- **Fading away and back**: a sync is running. It shows only when a sync takes more than a second, so it doesn't
  blink for small syncs. Point at it to see how far it is, for example "Syncing 42%, 84 of 200 items, about 1 minute
  left."
- **Orange**: something is wrong. Point at it to see what; click it to open **Settings > Sync**.

The dot takes the title text's colour, so it fits any title colour; the orange problem dot stands out.

## Turn it off

Clear **Keep this PC's shortcuts in sync with my other PCs**. This PC keeps everything as it is and stops
syncing. The folder is not touched.

## What Google and Microsoft can see

- **Google Drive**: MDSHO asks only for the files it makes itself (the `drive.file` permission). It makes a folder
  **MDSHO Sync** in your My Drive, with one subfolder per PC, and can't see or change your other files. Google stores the
  sync files like any file in your Drive: your panels, buttons, notes, comments and snippets.
- **OneDrive**: MDSHO asks only for its own app folder (**Apps\MDSHO** in your OneDrive) and to stay signed in. It can't
  see your other files. Microsoft stores the sync files there.

MDSHO keeps the sign-in on this PC only, protected by Windows for your Windows account; it never goes into the sync
files. **Disconnect** signs this PC out and forgets the sign-in; for Google it also tells Google to cancel it. To take
MDSHO's access away from a Microsoft account completely, remove MDSHO in your Microsoft account's app permissions.

## The folder

The folder (or the MDSHO Sync folder in Google Drive, or the app folder in OneDrive) holds `sync.json`, which says which
kind of sync uses it, and one subfolder per PC, named by an ID; only that PC writes in it. Don't edit the files. Old files that
nothing uses any more are deleted after 7 days.
