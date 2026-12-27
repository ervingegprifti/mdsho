---
title: Back up, restore and move to another PC
permalink: /how-to/backups/
---

[MDSHO](../index.md) › How-to

# Back up, restore and move to another PC

This page helps you find your backups, keep a copy in the cloud, restore a backup and move MDSHO to another PC.

## Where your backups are

MDSHO backs up your panels, buttons and notes on its own, to `C:\Users\<you>\mdsho-backups`. It makes a backup:

- once a day, when something changed (`daily` in the file name);
- when you exit MDSHO after a change (`exit`);
- when you click **Back up now** (`manual`);
- at the first start of a new MDSHO version (`update`, or `dbupdate` when the version also upgrades the database);
- when this PC joins sync (`before-sync`).

It keeps the latest 10 backups of each PC, whatever the reason, and deletes older ones. Each file name has the PC's
name, the reason and the date, for example `MDSHO-backup-<PC>-daily-2026-11-15-091200.zip`, so you can tell them
apart in OneDrive or Google Drive too.

To see them, click **More options** (•••) in a panel's title bar and choose **Settings...**, choose **Backups** and click **Open** next to the folder.

> Backups and exports hold the real names of [blurred](look.md#blur-names) buttons, groups and panels, and also which ones
> are blurred.

## Change the backup settings

1. Click **More options** (•••) in a panel's title bar and choose **Settings...**, then choose **Backups**.
2. Tick or clear **Back up my shortcuts once a day**. It backs up only on days when something changed.
3. Under **Backups to keep**, choose how many of this PC's latest backups to keep: 3, 5, 10, 20 or 30. All of
   this PC's backups count, whatever the reason.

Each change is saved at once. **Last backup** shows when the last one was made. If a backup failed, the reason shows in
red at the bottom of the window.

## Keep a copy in the cloud

1. Click **More options** (•••) in a panel's title bar and choose **Settings...**, then choose **Backups**.
2. Click **...** (Change folder) next to **Folder** and pick a OneDrive or Google Drive folder, for example `G:\My Drive\mdsho-backups`.
3. Click **Back up now** to check that it works.

If you sync through OneDrive or Google Drive, you can instead tick **Keep my backups here too** on the **Sync** page.

Several PCs can share the same folder. Each PC deletes only its own old backups.

## Keep backups in the sync place

When this PC syncs (see [Sync your PCs](sync.md)), it can also keep its backups where it syncs: in the sync folder,
Google Drive or OneDrive.

1. Open **Settings** (••• › **Settings...**) and choose **Sync**.
2. Tick **Keep my backups here too**.

Each backup then also goes to this PC's own place there, in a `backups` folder, and the same number is kept. The backup
made when you exit MDSHO goes there the next time MDSHO starts, so closing stays quick; so does any backup that couldn't
be copied before. Your backup folder on this PC keeps its backups as before. If the copy can't be made (no connection, say), the backup is
still saved on this PC, and the reason shows in red on the Backups page.

## Restore a backup

1. Open **Settings** (**More options** (•••) in a panel's title bar › **Settings...**, or **Settings...** in the menu of the MDSHO icon in the taskbar's
   notification area) and choose **Backups**.
2. Click **Restore...**. The list shows every backup MDSHO finds: when it was made, which PC made it (**Who**),
   where it is (**This PC**, or the sync place when this PC syncs: the backups of all your PCs kept there), why it was
   made (**Reason**: Daily, On exit, Manual, App update, App and DB update or Before sync; — for older daily, exit
   and manual backups), and its size.
3. Pick one and click **Restore**. Or click **Browse...** to pick another `.zip` file, such as an export or a backup
   kept elsewhere.
4. MDSHO says when the file was made, which PC it is from, and how many panels, clones and buttons it has. Choose
   **Yes** to replace all your current panels and buttons on this PC with it. MDSHO saves a backup of your current
   data first.
5. MDSHO restarts to load the data.

## Move to another PC

1. On the old PC, open **Settings**, choose **Backups**, click **Export...** and save the `.zip` file. Or use the latest
   backup.
2. Copy the file to the new PC, or use a backup folder both PCs share.
3. Install MDSHO on the new PC from the Microsoft Store.
4. Open **Settings** > **Backups** > **Restore...**, click **Browse...**, pick the file and choose **Yes** to replace
   the sample panel.

> Set the backup folder on the new PC too. In a shared folder, each PC keeps its own backups, so the backups of the
> old PC stay until you delete them.
