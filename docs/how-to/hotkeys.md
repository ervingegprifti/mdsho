---
title: Send keys to an app with hotkeys
permalink: /how-to/hotkeys/
---

[MDSHO](../index.md) › How-to

# Send keys to an app with hotkeys

This page helps you press a key combination in another app with one double-click, for example Alt+O in scrcpy to turn
off a phone's screen, or Ctrl+Shift+F13 to start a recording in OBS.

## Make a hotkey

1. Right-click an empty part of the panel, or a group, and choose **New hotkey**. The **Edit hotkey** window opens.
2. Click the name in the title bar twice slowly to rename the hotkey, and press Enter.
3. Click the **Keys** box and press the keys, for example Alt+O. Backspace clears them, Esc cancels.
4. Pick the **App** the keys go to: one of the apps open now, or **Browse...** to choose its program.
5. Click **Save**.

The button shows a **K** as its icon. Hover over it to see what it sends, for example **Alt + O to scrcpy**.

To change a hotkey later, right-click it and choose **Edit hotkey...**.

### Keys the box can't catch

Windows takes some keys before the box sees them. Click **Other keys** to add them: **Win**, **Print Screen**,
**Pause**, **Esc**, **F13** to **F24**, and the media keys (**Play/Pause**, **Next Track**, **Previous Track**,
**Volume Up**, **Volume Down**, **Mute**). Picking a key keeps the Ctrl, Shift or Alt you already have; **Win** adds or
removes Win.

### An app with several windows

Type a part of the window's title in **Window title contains**, for example the phone's model in scrcpy. Leave it empty
to send to the app's window you used last.

### When the app isn't open

Under **If the app isn't open**, choose:

- **Tell me** (the default): MDSHO says the app is not open and sends nothing.
- **Start it, wait until its window shows, then send the keys**: MDSHO starts the app and waits up to 10 seconds for
  its window. This needs to know where the app is on this PC: pick it with **Browse...**, or open the app once and
  double-click the hotkey.

### Try it

Click **Test**. When you let go of the mouse button, MDSHO brings the app to the front and sends the keys as they are
in the window now, without saving.

## Send the keys

Double-click the hotkey. In a panel set to open buttons with a single click, click it once.

MDSHO waits until you let go of the mouse button and every key, brings the app's window to the front (restoring it if
it was minimised), checks it is really in front, and then presses the keys there. Enter does nothing on a hotkey, so
that nothing is sent by accident.

## When MDSHO can't send

MDSHO sends nothing when something isn't right, and tells you why:

- **The app is not open.** Open it, then double-click the hotkey again (or choose **Start it** in the hotkey).
- **Couldn't bring the app to the front.** Windows kept another window in front. Double-click the hotkey again.
- **Can't send keys to this app.** The app runs as administrator, and Windows doesn't let MDSHO send keys to it. Press
  the keys in the app yourself.
- **No window has that title.** The app is open, but none of its windows has the text of **Window title contains**.
- **Keys are still held down.** A key or mouse button was still pressed a while after the double-click.

## Keys Windows keeps

- Alt+Tab, Win+Tab and Alt+Esc switch windows: Windows acts on them, not the app. The edit window warns you.
- Ctrl+Alt+Del and Win+L can't be sent: Windows doesn't take them from an app. The edit window won't save them.

## On other PCs

Sync carries the hotkey's keys, app, window title and choice to your other PCs. Where the app's program is stays on
each PC: each PC finds its own. An MDSHO older than 2.3.0 shows a synced hotkey as a plain button.
