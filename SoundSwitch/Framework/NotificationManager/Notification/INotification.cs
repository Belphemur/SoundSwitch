/********************************************************************
* Copyright (C) 2015-2017 Antoine Aflalo
*
* This program is free software; you can redistribute it and/or
* modify it under the terms of the GNU General Public License
* as published by the Free Software Foundation; either version 2
* of the License, or (at your option) any later version.
*
* This program is distributed in the hope that it will be useful,
* but WITHOUT ANY WARRANTY; without even the implied warranty of
* MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
* GNU General Public License for more details.
********************************************************************/

using System.Collections.Generic;
using System.Drawing;

using JetBrains.Annotations;

using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Audio;
using SoundSwitch.Framework.Factory;
using SoundSwitch.Framework.NotificationManager.Notification.Configuration;
using SoundSwitch.Model;

namespace SoundSwitch.Framework.NotificationManager.Notification;

public interface INotification : IEnumImpl<NotificationType>
{
    /// <summary>
    /// Configuration of the Notification
    /// </summary>
    INotificationConfiguration Configuration { get; set; }

    /// <summary>
    /// Notify the change of default audio device
    /// </summary>
    /// <param name="audioDevice"></param>
    void NotifyDefaultChanged(DeviceFullInfo audioDevice);

    /// <summary>
    /// Notify when a profile has changed
    /// </summary>
    /// <param name="profile"></param>
    /// <param name="icon"></param>
    /// <param name="processId"></param>
    void NotifyProfileChanged(Profile.Profile profile, [CanBeNull] Bitmap icon, uint? processId);

    /// <summary>
    /// Notify when an App Rule has been matched
    /// </summary>
    /// <param name="rule">The rule that matched</param>
    /// <param name="pair">The pair that was applied; its stored device names are the fallback</param>
    /// <param name="processName">Name of the matched process, shown in the title</param>
    /// <param name="playback">Playback device resolved by the switch, null when the role wasn't set or didn't resolve</param>
    /// <param name="recording">Recording device resolved by the switch, null when the role wasn't set or didn't resolve</param>
    /// <param name="flowsWritten">The flows the switch actually wrote</param>
    /// <param name="icon">Process icon</param>
    /// <param name="processId">Matched process id</param>
    void NotifyAppRuleMatched(AppSoundRule rule, AppSoundRuleDevicePair pair, string processName, [CanBeNull] DeviceFullInfo playback, [CanBeNull] DeviceFullInfo recording, IReadOnlyCollection<EDataFlow> flowsWritten, [CanBeNull] Bitmap icon, uint processId);

    /// <summary>
    /// Notify that an App Rule hotkey was pressed but its application isn't running
    /// </summary>
    /// <param name="rule"></param>
    void NotifyAppRuleNoProcess(AppSoundRule rule);

    /// <summary>
    /// Notify that an App Rule hotkey was pressed but none of the rule's devices is available
    /// </summary>
    /// <param name="rule"></param>
    void NotifyAppRuleNoDevice(AppSoundRule rule);

    /// <summary>
    /// Notify about the mute state having changed
    /// </summary>
    void NotifyMicrophoneMuteChanged(string deviceId, string microphoneName, bool newMuteState);

    /// <summary>
    /// Does this notification support showing an icon
    /// </summary>
    bool SupportIcon => false;

    /// <summary>
    /// Called when the set sound changed
    /// </summary>
    /// <param name="newSound"></param>
    void OnSoundChanged(CachedSound newSound);

    /// <summary>
    /// Does the notification support a Custom Sound
    /// </summary>
    /// <returns></returns>
    bool SupportCustomSound();

    /// <summary>
    /// Is this notification available
    /// </summary>
    /// <returns></returns>
    bool IsAvailable();
}
