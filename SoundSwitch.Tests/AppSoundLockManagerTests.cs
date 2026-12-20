using System;
using System.Text.RegularExpressions;

using FluentAssertions;

using NUnit.Framework;

using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Configuration;
using SoundSwitch.Model;
using SoundSwitch.Services;

namespace SoundSwitch.Tests;

[TestFixture]
public class AppSoundLockManagerTests
{
    [Test]
    public void IsRegexOrGlobMatch_ShouldMatchInvalidRegexAsGlobForWindowTitle()
    {
        var matched = AppSoundLockManager.IsRegexOrGlobMatch("Sleepy browser tab", "*Sleepy*", RegexOptions.IgnoreCase);

        matched.Should().BeTrue();
    }

    [Test]
    public void IsRegexOrGlobMatch_ShouldMatchInvalidRegexAsGlobForProcessPattern()
    {
        var matched = AppSoundLockManager.IsRegexOrGlobMatch(@"C:\Apps\Sleepy\App.exe", @"*\Sleepy\*.exe", RegexOptions.IgnoreCase);

        matched.Should().BeTrue();
    }

    [Test]
    public void IsRegexOrGlobMatch_ShouldStillSupportRegexPatterns()
    {
        var matched = AppSoundLockManager.IsRegexOrGlobMatch("Window - YouTube", ".*YouTube.*", RegexOptions.IgnoreCase);

        matched.Should().BeTrue();
    }

    private const string PlaybackId = "{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}";
    private const string OtherPlaybackId = "{0.0.0.00000000}.{22222222-2222-2222-2222-222222222222}";
    private const string RecordingId = "{0.0.1.00000000}.{33333333-3333-3333-3333-333333333333}";
    private const string DeviceName = "Speakers (Realtek(R) Audio)";
    private const string OtherDeviceName = "Headphones (USB Audio)";

    private static DeviceFullInfo ActiveDevice(string name, string id, EDataFlow type) =>
        new(name, id, type, "", EDeviceState.Active, false);

    private static DeviceInfo StoredDevice(string name, string id, EDataFlow type) =>
        new(name, id, type, false, DateTime.UtcNow);

    // The manager wires DeviceUsability over the lister; CanApplyPair is the only behaviour
    // these tests drive, so the other collaborators are left unset (the constructor only stores them).
    private static AppSoundLockManager CreateManager(IAudioDeviceLister lister) =>
        new(new SoundSwitchConfiguration(), null, null, null, null, lister, null);

    [Test]
    public void CanApplyPair_PlaybackActive_ReturnsTrue()
    {
        var pair = new AppSoundRuleDevicePair { Playback = StoredDevice(DeviceName, PlaybackId, EDataFlow.eRender) };
        using var lister = new FakeAudioDeviceLister(ActiveDevice(DeviceName, PlaybackId, EDataFlow.eRender));

        CreateManager(lister).CanApplyPair(pair).Should().BeTrue();
    }

    [Test]
    public void CanApplyPair_RecordingActive_ReturnsTrue()
    {
        var pair = new AppSoundRuleDevicePair { Recording = StoredDevice(DeviceName, RecordingId, EDataFlow.eCapture) };
        using var lister = new FakeAudioDeviceLister(ActiveDevice(DeviceName, RecordingId, EDataFlow.eCapture));

        CreateManager(lister).CanApplyPair(pair).Should().BeTrue();
    }

    [Test]
    public void CanApplyPair_NoSideActive_ReturnsFalse()
    {
        var pair = new AppSoundRuleDevicePair
        {
            Playback = StoredDevice(DeviceName, PlaybackId, EDataFlow.eRender),
            Recording = StoredDevice(DeviceName, RecordingId, EDataFlow.eCapture)
        };
        using var lister = new FakeAudioDeviceLister(ActiveDevice(OtherDeviceName, OtherPlaybackId, EDataFlow.eRender));

        CreateManager(lister).CanApplyPair(pair).Should().BeFalse();
    }
}
