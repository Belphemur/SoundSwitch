---
title: Microphone on/off stopped working
description: If microphone switching suddenly stops working, make sure Windows still uses your intended mic as the default communication device.
---

# Microphone on/off stopped working

If SoundSwitch no longer toggles your microphone correctly, check your Windows default communication device.

In this case, the issue was caused by a different audio device being set as the **default communication device**. Once the intended microphone was set back as the default, microphone on/off worked again.

::: tip Pick the microphone explicitly
Instead of relying on the Windows default communication device, choose the exact input in **Settings → Recording → Mute microphone**. SoundSwitch then keeps muting that device even if Windows changes its default.

If your apps each capture a different microphone, choose **All microphones** there instead: one press of the mute hotkey mutes every connected input, so an app that picked its own device is covered too. A microphone whose mute state cannot be read is skipped while the others are still muted, so an app capturing that one can stay audible — see [Recording](../configuration/recording.md#mute-target) for the details.
:::

## How to fix it

1. In SoundSwitch, open **Settings → General** and make sure **Switch Default Communication Device** is enabled.
2. Open **Windows Settings → System → Sound** and go to **Input**.
3. Select the microphone you want SoundSwitch to toggle and ensure it is set as the **default communication device**.

---

_Source: [#2183](https://github.com/Belphemur/SoundSwitch/discussions/2183#discussioncomment-17106232)_
