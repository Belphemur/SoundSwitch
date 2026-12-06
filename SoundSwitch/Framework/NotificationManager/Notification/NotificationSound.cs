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

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;

using SoundSwitch.Audio.Manager.Interop.Enum;

using SoundSwitch.Audio.Manager;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Audio;
using SoundSwitch.Framework.Audio.Play;
using SoundSwitch.Framework.NotificationManager.Notification.Configuration;
using SoundSwitch.Framework.Telemetry;
using SoundSwitch.Framework.Threading;
using SoundSwitch.Localization;
using SoundSwitch.Model;

namespace SoundSwitch.Framework.NotificationManager.Notification;

internal class NotificationSound : INotification
{
    private CancellationTokenSource _cancellationTokenSource;
    public NotificationType TypeEnum => NotificationType.SoundNotification;
    public string Label => SettingsStrings.notification_option_sound;
    public INotificationConfiguration Configuration { get; set; }

    public void NotifyDefaultChanged(DeviceFullInfo audioDevice)
    {
        if (audioDevice.Type != EDataFlow.eRender) return;

        TelemetryService.TrackNotificationSound();

        CachedSound soundNotification;

        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = new CancellationTokenSource();

        if (CustomSoundCheck(audioDevice))
            soundNotification = Configuration.CustomSound;
        else
            soundNotification = new CachedSound(GetStreamCopy());

        JobScheduler.Instance.ScheduleJob(new PlaySoundJob(audioDevice.Id, soundNotification), _cancellationTokenSource.Token);
    }

    public void NotifyProfileChanged(Profile.Profile profile, Bitmap icon, uint? processId)
    {
        if (profile.Playback == null) return;

        try
        {
            var audioDevice = AudioSwitcher.Instance.GetDevice(profile.Playback.Id);
            if (audioDevice == null) return;
            // The AudioDevice properties are an immutable snapshot — safe to read off the ComThread.
            // The DeviceFullInfo owns the AudioDevice; NotifyDefaultChanged only reads it, so the
            // using disposes both here (previously the device leaked on this path).
            using var device = new DeviceFullInfo(audioDevice);
            NotifyDefaultChanged(device);
        }
        catch (Exception)
        {
            //Ignored
        }
    }

    public void NotifyAppRuleMatched(AppSoundRule rule, AppSoundRuleDevicePair pair, string processName, DeviceFullInfo playback, DeviceFullInfo recording, IReadOnlyCollection<EDataFlow> flowsWritten, Bitmap icon, uint processId)
    {
        if (playback != null)
        {
            NotifyDefaultChanged(playback);
        }
    }

    public void NotifyAppRuleNoProcess(AppSoundRule rule) { }

    public void NotifyAppRuleNoDevice(AppSoundRule rule) { }

    public void NotifyMicrophoneMuteChanged(string deviceId, string microphoneName, bool newMuteState)
    {
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = new CancellationTokenSource();

        CachedSound soundNotification;
        if (HasCustomSound())
            soundNotification = Configuration.CustomSound;
        else
            soundNotification = new CachedSound(GetStreamCopy());

        JobScheduler.Instance.ScheduleJob(new PlaySoundJob(null, soundNotification), _cancellationTokenSource.Token);
    }

    public void OnSoundChanged(CachedSound newSound) => Configuration.CustomSound = newSound;

    public bool SupportCustomSound() => true;

    public bool IsAvailable() => true;

    public bool CustomSoundCheck(DeviceFullInfo audioDevice) => audioDevice.Type == EDataFlow.eRender && Configuration.CustomSound != null && File.Exists(Configuration.CustomSound.FilePath);

    private bool HasCustomSound() =>
        Configuration.CustomSound != null && File.Exists(Configuration.CustomSound.FilePath);

    private MemoryStream GetStreamCopy()
    {
        lock (this)
        {
            Configuration.DefaultSound.Position = 0;
            var memoryStreamedSound = new MemoryStream();
            Configuration.DefaultSound.CopyTo(memoryStreamedSound);
            memoryStreamedSound.Position = 0;
            return memoryStreamedSound;
        }
    }
}
