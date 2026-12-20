---
title: Why can't I select two identical devices separately?
description: SoundSwitch identifies devices by name so they keep working when moved to another USB port. Two devices with the same name must be renamed to be selected independently.
---

# Why can't I select two identical devices separately?

If you own two devices with the **same name** — two identical USB dongles, two monitors with built-in speakers — ticking one in SoundSwitch ticks both, and unticking one unticks both. This page explains why that happens, why it is not a bug we can simply "fix", and how to make SoundSwitch tell them apart.

## Why SoundSwitch can't tell them apart

SoundSwitch switches between the devices you tick, so it needs to *remember which device you meant* when the app restarts or the device comes back.

Here is the problem: **Windows gives a device a new internal ID every time it lands on a different USB port.** Plug the same headset into another port tomorrow, and Windows treats it as a brand-new device. If SoundSwitch only remembered that internal ID, your headset would stop being switchable after every port change — the app would be looking for a device that, from its point of view, no longer exists.

So instead of relying only on IDs, SoundSwitch matches devices by **name**. The name is the one thing that survives moving the device around, reinstalling drivers, and Windows updates.

That design has one consequence: the name has to be **unique**. When two devices report the exact same name, the name no longer points at one specific device — it points at both. SoundSwitch can't know which one you meant, so ticking one ticks "the device named X", and both of them are named X.

## Why we don't change this logic

A fix that distinguished identical devices by their internal IDs was [carefully reviewed](https://github.com/Belphemur/SoundSwitch/pull/2688) and **not accepted**, on purpose. Distinguishing identical devices requires relying on IDs — and IDs change every time the device changes port. Testing that approach on real hardware showed the worst case clearly: a headset moved to a new USB port could disappear from the switcher entirely until manually re-ticked in the settings.

Trading "two identical dongles behave like two devices" for "my headset stops working every time I change ports" is a bad deal: the second situation is much more common and much more painful. Renaming is the cheaper, permanent solution, and it needs to be done only once.

## The fix: give the devices different names

Rename one (or both) of the devices so each name is unique — SoundSwitch will then treat them as the two different devices they are:

1. Open **SoundSwitch** → **Playback Devices** (or **Recording Devices**).
2. **Double-click** the device you want to distinguish.
3. Type a new name — for example `Speakers (UGREEN-BT501)` → `UGREEN-BT501 (desk)`.
4. Click **Save**, then re-tick the renamed device so it's part of the cycle.

You can also rename devices through Windows itself; the full step-by-step (with screenshots) is in [How do I rename a device or change its icon?](./rename-device.md).

---

_Sources: [#2675](https://github.com/Belphemur/SoundSwitch/issues/2675), [#2688](https://github.com/Belphemur/SoundSwitch/pull/2688)_
