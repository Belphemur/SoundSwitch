/********************************************************************
 * Copyright (C) 2015 Jeroen Pelgrims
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

using SoundSwitch.Audio.Manager.Interop.Enum;

using SoundSwitch.Common.Framework.Audio.Collection;
using SoundSwitch.Common.Framework.Audio.Device;

namespace SoundSwitch.Model;

/// <summary>
/// Audio device operations: selection, cycling, microphone mute control.
/// </summary>
public interface IDeviceService
{
    /// <summary>
    /// Devices selected for Switching
    /// </summary>
    DeviceCollection<DeviceInfo> SelectedDevices { get; }

    /// <summary>
    /// An union between the Active audio devices and selected playback devices
    /// </summary>
    IEnumerable<DeviceFullInfo> AvailablePlaybackDevices { get; }

    /// <summary>
    /// An union between the Active audio devices and selected recording devices
    /// </summary>
    IEnumerable<DeviceFullInfo> AvailableRecordingDevices { get; }

    /// <summary>
    /// When the selected list of device to switch from is changed.
    /// </summary>
    event EventHandler<DeviceListChanged> SelectedDeviceChanged;

    /// <summary>
    /// The Default device has been changed.
    /// </summary>
    event EventHandler<DeviceDefaultChangedEvent> DefaultDeviceChanged;

    /// <summary>
    /// The mute state of the tracked microphone (configured mute device, else the
    /// default communication input) changed.
    /// </summary>
    event EventHandler<MicrophoneMuteChangedEventArgs> DefaultMicMuteChanged;

    /// <summary>
    /// The microphone the mute actions target changed: the configured mute device was
    /// edited, or a device arrival/removal re-resolved the stored target.
    /// </summary>
    event EventHandler MuteTargetChanged;

    bool SelectDevice(DeviceFullInfo device);
    bool UnselectDevice(DeviceFullInfo device);
    bool SetActiveDevice(DeviceInfo device);
    bool CycleActiveDevice(EDataFlow type);
    (string DeviceName, bool IsMuted)? ToggleMicrophoneMute();

    /// <summary>
    /// The display-grade mute state of the tracked microphone: the configured mute device, else
    /// the default communication input — in mute-all mode the aggregate of the lister's cached
    /// endpoint states (the cheap read the tray icon repaints on).
    /// </summary>
    (string DeviceName, bool IsMuted)? GetMicrophoneMuteState();

    /// <summary>
    /// The decision-grade mute state for automation surfaces (IPC <c>MicrophoneStateRequest</c>,
    /// CLI mute): in mute-all mode the aggregate is re-read live from every active capture
    /// endpoint, because a cached verdict can lag a state change made outside the app.
    /// </summary>
    (string DeviceName, bool IsMuted)? GetMicrophoneMuteStateLive();

    (string DeviceName, bool IsMuted)? SetMicrophoneMuteState(bool muteState);
    (string DeviceName, bool IsMuted)? SetMicrophoneMuteState(string deviceId, bool muteState);
}
