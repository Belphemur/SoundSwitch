using System;
using System.Collections.Generic;
using System.Linq;

using FluentAssertions;

using NUnit.Framework;

using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Configuration;
using SoundSwitch.Framework.WinApi;
using SoundSwitch.Model;

namespace SoundSwitch.Tests;

[TestFixture]
public class DeviceServiceSelectionTests
{
    private HashSet<DeviceInfo> _originalSelection;

    [SetUp]
    public void SetUp() => _originalSelection = AppConfigs.Configuration.SelectedDevices;

    // In-memory only, the configuration file is never written.
    [TearDown]
    public void TearDown() => AppConfigs.Configuration.SelectedDevices = _originalSelection;

    [TestCase(EDataFlow.eRender)]
    [TestCase(EDataFlow.eCapture)]
    public void AvailableDevices_SelectedUnitUnplugged_DoesNotOfferItsUnselectedTwin(EDataFlow type)
    {
        var selected = new DeviceFullInfo("Headset (UGREEN BT501)", "first", type, "", EDeviceState.Unplugged, true);
        var twin = new DeviceFullInfo("Headset (2- UGREEN BT501)", "second", type, "", EDeviceState.Active, true);
        AppConfigs.Configuration.SelectedDevices = [selected];

        var errorEvents = new ErrorEvents();
        var settings = new SettingsService(errorEvents, new HotkeyRegistry());
        var service = new DeviceService(new FakeAudioDeviceLister(selected, twin), errorEvents, settings, settings, new NotificationSettingsService());

        var available = type == EDataFlow.eRender ? service.AvailablePlaybackDevices : service.AvailableRecordingDevices;

        available.Should().BeEmpty();
    }
}
