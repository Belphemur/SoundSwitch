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

using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Audio;
using SoundSwitch.Framework.NotificationManager.Notification.Configuration;
using SoundSwitch.Localization;
using SoundSwitch.Model;

namespace SoundSwitch.Framework.NotificationManager.Notification;

internal class NotificationNone : INotification
{
    public NotificationType TypeEnum => NotificationType.NoNotification;
    public string Label => SettingsStrings.none;

    public INotificationConfiguration Configuration { get; set; }

    public void NotifyDefaultChanged(DeviceFullInfo audioDevice) { }

    public void NotifyProfileChanged(Profile.Profile profile, Bitmap icon, uint? processId) { }

    public void NotifyAppRuleMatched(AppSoundRule rule, AppSoundRuleDevicePair pair, string processName, DeviceFullInfo playback, DeviceFullInfo recording, IReadOnlyCollection<EDataFlow> flowsWritten, Bitmap icon, uint processId) { }

    public void NotifyAppRuleNoProcess(AppSoundRule rule) { }

    public void NotifyAppRuleNoDevice(AppSoundRule rule) { }

    public void NotifyMicrophoneMuteChanged(string deviceId, string microphoneName, bool newMuteState) { }

    public void OnSoundChanged(CachedSound newSound) { }

    public bool SupportCustomSound() => false;

    public bool IsAvailable() => true;
}
