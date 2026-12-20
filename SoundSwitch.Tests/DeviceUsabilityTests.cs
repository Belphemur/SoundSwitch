using System;

using FluentAssertions;

using NUnit.Framework;

using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Audio;

namespace SoundSwitch.Tests;

/// <summary>
/// The single cycle-usability predicate: a stored <see cref="DeviceInfo"/> is usable when the
/// lister's Active snapshot matches it (id first, then the shared resolver's path/name fallback).
/// </summary>
[TestFixture]
public class DeviceUsabilityTests
{
    private const string PlaybackId = "{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}";
    private const string OtherPlaybackId = "{0.0.0.00000000}.{22222222-2222-2222-2222-222222222222}";
    private const string Name = "Speakers (Realtek(R) Audio)";

    private static DeviceFullInfo Device(string name, string id, EDeviceState state = EDeviceState.Active) =>
        new(name, id, EDataFlow.eRender, "", state, false);

    private static DeviceInfo Stored(string name, string id) =>
        new(name, id, EDataFlow.eRender, false, DateTime.UtcNow);

    [Test]
    public void IsUsable_ActiveById_ReturnsTrue()
    {
        using var lister = new FakeAudioDeviceLister(Device(Name, PlaybackId));
        var usability = new DeviceUsability(lister);

        usability.IsUsable(Stored(Name, PlaybackId)).Should().BeTrue();
    }

    [Test]
    public void IsUsable_AbsentId_ReturnsFalse()
    {
        using var lister = new FakeAudioDeviceLister(Device("Headphones (USB Audio)", OtherPlaybackId));
        var usability = new DeviceUsability(lister);

        usability.IsUsable(Stored(Name, PlaybackId)).Should().BeFalse();
    }

    [Test]
    public void IsUsable_DevicePresentButNotActive_ReturnsFalse()
    {
        using var lister = new FakeAudioDeviceLister(Device(Name, PlaybackId, EDeviceState.Unplugged));
        var usability = new DeviceUsability(lister);

        usability.IsUsable(Stored(Name, PlaybackId)).Should().BeFalse();
    }

    [Test]
    public void IsUsable_IdChanged_FallsBackToStablePath()
    {
        const string path = @"USB\VID_1234&PID_5678&MI_00\6&2a3f5d7&0&0000";
        var stored = new DeviceInfo("Old name (Realtek(R) Audio)", $"{{0.0.0.00000000}}.{{{path}}}.{{aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa}}", EDataFlow.eRender, false, DateTime.UtcNow);
        var active = Device("New name (Realtek(R) Audio)", $"{{0.0.0.00000000}}.{{{path}}}.{{cccccccc-cccc-cccc-cccc-cccccccccccc}}");
        using var lister = new FakeAudioDeviceLister(active);
        var usability = new DeviceUsability(lister);

        usability.IsUsable(stored).Should().BeTrue();
    }
}
