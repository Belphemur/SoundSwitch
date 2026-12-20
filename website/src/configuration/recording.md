---
title: Recording Settings
description: Pick which microphones and recording devices SoundSwitch cycles through, choose which microphone the mute hotkey controls — or mute every microphone at once — and set the input switch hotkey.
---

# Recording

![Recording tab](/images/Recording.png)

The **Recording** tab is where you choose which audio input devices (microphones, line-in, etc.) SoundSwitch will cycle through.

## Selecting Devices

The main area lists all recording devices detected by Windows, grouped by their connection status:

- **Connected** — Devices that are currently active and available.
- **Disconnected** — Devices that are currently unplugged or disabled.

Check the boxes next to the devices you want to include in the rotation. Devices you have checked appear in the **Selected** group. SoundSwitch will only switch between the checked devices when you use the hotkey.

## Mute Target

The **Mute microphone** dropdown at the bottom of the tab chooses which input the **Toggle mute** hotkey (and the tray/CLI mute action) controls:

- **Windows default input** — Mutes the Windows default communication input (default).
- **All microphones** — Applies the mute to every connected microphone at once. One press mutes them all as soon as any of them is live; the next press unmutes them all once every microphone was muted. Each microphone whose mute state changes gets its own notification — what that feedback looks like depends on the microphone mute notification style: a banner or a Windows toast can name each microphone, a sound is audible but does not tell you which microphone changed, and with notifications off there is no feedback at all. A microphone that cannot be muted is logged and skipped — the others are still muted.
- **A specific device** — Mutes exactly the chosen input, even a virtual input such as NVIDIA Broadcast or a virtual cable, whether or not it is part of the switching rotation.

**All microphones** is the safest choice when your apps pick their own device — Discord and Teams can capture a different microphone than the Windows default, which is why a single-device mute sometimes leaves you audible even though SoundSwitch reported the mute. Like any Windows endpoint mute, this mutes the microphone inputs; an application that captures a device in exclusive mode can bypass endpoint mute, so treat it as the strongest mute Windows offers rather than a guaranteed input cutoff.

Choosing **All microphones** keeps a previously selected device stored in the configuration, but nothing is restored automatically: picking another entry — including **Windows default input** — replaces or clears that stored selection, so to go back to a specific microphone you pick it from the list again.

SoundSwitch remembers your choice and will do its best to find the microphone again if it disappears. While it is unavailable, the mute hotkey uses the Windows default input.

## Mute Banners

![Mute banner option](/images/Notifications.png)

Microphone mute notifications are configured on the **Notifications** tab. The **Show mute banners only for selected input** option under **Banner Options** decides how much you see:

- **Checked (default)** — A banner appears only for the microphone selected in **Mute microphone**. Mute changes on your other microphones stay silent.
- **Unchecked** — A banner appears for every microphone mute change.

This option only limits **banners**, and banners only appear while the microphone mute notification is set to **Banner** (see [Notifications](notifications.md)). If you use a Windows toast or a sound for microphone mute notifications, every microphone keeps notifying you regardless. The limit also does not apply while **All microphones** is selected in **Mute microphone**: every microphone is in scope for banner notifications when its state changes. With a fading style, only the microphones whose state actually changed show a banner on a given press — one that was already muted does not get another; with the persistent style, one banner is pinned for each currently muted microphone.

See [Notifications](notifications.md) for the Microphone On/Off notification styles.

## Hotkey Settings

At the bottom of the tab, you have two independent hotkey controls:

- **Switch device** — Sets the hotkey for cycling through your selected recording devices (the default is `Ctrl + Alt + F7`).
- **Toggle mute** — Sets a separate hotkey to instantly mute or unmute the microphone chosen in **Mute microphone** above (the default is `Ctrl + Alt + M`). With the default target, this is the Windows default communication microphone; with **All microphones**, the hotkey mutes every connected microphone at once.
- **Hotkey enabled** — Each hotkey has its own checkbox. Check it to activate the shortcut, or uncheck it to disable it.

To set a hotkey, click the corresponding input field and press the desired key combination. SoundSwitch will register the shortcut immediately.
