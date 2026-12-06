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

using SoundSwitch.Framework.Audio;
using SoundSwitch.Framework.DeviceCyclerManager.DeviceCycler;
using SoundSwitch.Framework.Factory;
using SoundSwitch.Model;

namespace SoundSwitch.Framework.DeviceCyclerManager;

public class DeviceCyclerFactory(IAppSettings appSettings, IDeviceService deviceService, IAudioDeviceLister audioDeviceLister) : AbstractFactory<DeviceCyclerType, IDeviceCycler>(AllCycler(appSettings, deviceService, audioDeviceLister))
{
    private static IEnumImplList<DeviceCyclerType, IDeviceCycler> AllCycler(IAppSettings appSettings, IDeviceService deviceService, IAudioDeviceLister audioDeviceLister)
    {
        var deviceUsability = new DeviceUsability(audioDeviceLister);
        return new EnumImplList<DeviceCyclerType, IDeviceCycler>
        {
            new DeviceCyclerAvailable(appSettings, deviceService, deviceUsability),
            new DeviceCyclerAll(appSettings, audioDeviceLister, deviceUsability)
        };
    }
}
