using System;
using System.Collections.Generic;

using FluentAssertions;


using NUnit.Framework;

using SoundSwitch.Audio.Manager;
using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Audio;
using SoundSwitch.Framework.DeviceCyclerManager;
using SoundSwitch.Framework.DeviceCyclerManager.DeviceCycler;
using SoundSwitch.Framework.WinApi;
using SoundSwitch.Model;

namespace SoundSwitch.Tests;

[TestFixture]
public class DeviceCyclerTests
{
    private class TestDeviceCycler(List<DeviceFullInfo> devices, IAppSettings appSettings)
        : ADeviceCycler(appSettings, new DeviceUsability(new FakeAudioDeviceLister(devices.ToArray())))
    {
        public override DeviceCyclerType TypeEnum => DeviceCyclerType.Available;
        public override string Label => "Test Cycler";

        protected override IEnumerable<DeviceFullInfo> GetDevices(EDataFlow type)
        {
            return devices;
        }

        public DeviceInfo Next(DeviceInfo[] candidates, string currentDefaultId) => GetNextUsableDevice(candidates, currentDefaultId);
    }

    private const string CurrentId = "{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}";
    private const string DisconnectedId = "{0.0.0.00000000}.{22222222-2222-2222-2222-222222222222}";
    private const string OtherId = "{0.0.0.00000000}.{33333333-3333-3333-3333-333333333333}";

    private static DeviceFullInfo Device(string name, string id) =>
        new(name, id, EDataFlow.eRender, "", EDeviceState.Active, false);

    [Test]
    public void GetNextUsableDevice_SkipsADeviceThatIsNoLongerActive()
    {
        var current = Device("Current speakers", CurrentId);
        var disconnected = Device("Disconnected headset", DisconnectedId);
        var other = Device("Other speakers", OtherId);
        var settings = new SettingsService(new ErrorEvents(), new HotkeyRegistry());
        // The shared predicate sees the lister's Active snapshot, which no longer contains the headset.
        var cycler = new TestDeviceCycler(new List<DeviceFullInfo> { current, other }, settings);

        var next = cycler.Next(new DeviceInfo[] { current, disconnected, other }, current.Id);

        next.Id.Should().Be(OtherId);
    }

    [Test]
    public void TestCycleAudioDevice_WhenDeviceIsAlreadyDefault_ReturnsFalse()
    {
        if (Environment.GetEnvironmentVariable("CI") != null)
        {
            Assert.Ignore("CI doesn't have audio device to make this test work");
        }

        using var enumerator = AudioSwitcher.Instance.GetAudioEndpoints(EDataFlow.eRender, EDeviceState.Active).GetEnumerator();
        if (!enumerator.MoveNext())
        {
            Assert.Ignore("No active playback devices found to run the test");
        }

        var singleDevice = enumerator.Current;
        var cycler = new TestDeviceCycler(new List<DeviceFullInfo> { singleDevice }, new SettingsService(new ErrorEvents(), new HotkeyRegistry()));
        using var originalDefault = AudioSwitcher.Instance.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole);

        try
        {
            // Arrange: force singleDevice to be the system default
            AudioSwitcher.Instance.SwitchTo(singleDevice.Id, ERole.eConsole);
            AudioSwitcher.Instance.SwitchTo(singleDevice.Id, ERole.eMultimedia);

            // Act & Assert: device is already the default, so cycling should return false
            cycler.CycleAudioDevice(EDataFlow.eRender).Should().BeFalse();

            // Assert default endpoint ID is unchanged
            using var currentDefault = AudioSwitcher.Instance.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole);
            currentDefault?.Id.Should().Be(singleDevice.Id);
        }
        finally
        {
            if (originalDefault != null)
            {
                AudioSwitcher.Instance.SwitchTo(originalDefault.Id, ERole.eConsole);
                AudioSwitcher.Instance.SwitchTo(originalDefault.Id, ERole.eMultimedia);
            }
        }
    }

    [Test]
    public void TestCycleAudioDevice_WhenDeviceIsNotDefault_ReturnsTrueAndSetsDefault()
    {
        if (Environment.GetEnvironmentVariable("CI") != null)
        {
            Assert.Ignore("CI doesn't have audio device to make this test work");
        }

        using var enumerator = AudioSwitcher.Instance.GetAudioEndpoints(EDataFlow.eRender, EDeviceState.Active).GetEnumerator();
        if (!enumerator.MoveNext())
        {
            Assert.Ignore("No active playback devices found to run the test");
        }

        var singleDevice = enumerator.Current;

        if (!enumerator.MoveNext())
        {
            Assert.Ignore("Need at least 2 active playback devices to test the mismatched-default scenario");
        }

        var otherDevice = enumerator.Current;
        var cycler = new TestDeviceCycler(new List<DeviceFullInfo> { singleDevice }, new SettingsService(new ErrorEvents(), new HotkeyRegistry()));
        using var originalDefault = AudioSwitcher.Instance.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole);

        try
        {
            // Arrange: make otherDevice the system default so singleDevice is not the default
            AudioSwitcher.Instance.SwitchTo(otherDevice.Id, ERole.eConsole);
            AudioSwitcher.Instance.SwitchTo(otherDevice.Id, ERole.eMultimedia);

            // Act & Assert: singleDevice is not the default, so cycling should activate it and return true
            cycler.CycleAudioDevice(EDataFlow.eRender).Should().BeTrue();

            // Assert default endpoint is now singleDevice
            using var currentDefault = AudioSwitcher.Instance.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole);
            currentDefault?.Id.Should().Be(singleDevice.Id);
        }
        finally
        {
            if (originalDefault != null)
            {
                AudioSwitcher.Instance.SwitchTo(originalDefault.Id, ERole.eConsole);
                AudioSwitcher.Instance.SwitchTo(originalDefault.Id, ERole.eMultimedia);
            }
        }
    }
}
