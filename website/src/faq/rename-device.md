---
title: How do I rename an audio device?
description: Rename audio devices or change their icon directly from SoundSwitch when Windows shows two devices with the same name.
---

# How do I rename a device or change its icon?

## Why rename a device?

When two devices share the same name (for example, two identical USB dongles, or two identical monitors with built-in speakers), you can select each one separately in SoundSwitch, but both show up under the same name. Renaming one of them makes it easy to see which is which, and helps SoundSwitch recognize the right one if Windows gives it a new identifier, for example after you plug it into another USB port.

## How to rename

1. Open **SoundSwitch** → **Playback Devices** (or **Recording Devices**).
2. **Double-click** the device you want to rename.
3. Type the new name and choose an icon if you'd like.
4. Click **Save**.

![Renaming a device](/images/faq/rename-device.gif)

After renaming, re-tick the device in SoundSwitch so it's included in the cycle.

## What icon size should I use?

For best results, provide an **`.ico` file containing 8×8 and 16×16 sizes**:

- **8×8** is used for the system tray.
- **16×16** is used inside the notification banner.

Windows requires the file to be a real `.ico` (not a renamed `.png`).

---

_Sources: [#702](https://github.com/Belphemur/SoundSwitch/discussions/702), [#1108](https://github.com/Belphemur/SoundSwitch/discussions/1108)_
