using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using FluentAssertions;

using NUnit.Framework;

using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Audio.Microphone;
using SoundSwitch.Framework.Configuration;
using SoundSwitch.Framework.NotificationManager;
using SoundSwitch.Framework.WinApi;
using SoundSwitch.Localization;
using SoundSwitch.Model;
using SoundSwitch.Services;

namespace SoundSwitch.Tests;

/// <summary>
///     Mute-all semantics (ADR docs/design/mute-target/2026-12-06-mute-all-microphones.md):
///     the flag turns the mute action into an any-hot-is-hot toggle over every active capture
///     endpoint, widens the tracked-mic set for the mute-state tray icon, overrides the banner
///     scope, and keeps one pending notification per microphone. Composed like
///     <see cref="CompositionRootTests.ComposeDeviceService" /> with a fake toggler injected at
///     the constructor seam, so no audio COM is involved.
/// </summary>
[TestFixture]
public class MuteAllMicrophonesTests
{
    private const string FirstMicId = "{test.2647}.mute-all.first";
    private const string SecondMicId = "{test.2647}.mute-all.second";
    private static readonly string AllMicrophonesLabel = SettingsStrings.ResourceManager.GetString("mute.target.all") ?? "mute.target.all";

    private bool _originalMuteAll;
    private bool _originalLimitBanners;
    private DeviceInfo _originalMuteTarget;

    [SetUp]
    public void SetUp()
    {
        _originalMuteAll = AppConfigs.Configuration.MuteAllMicrophones;
        _originalLimitBanners = AppConfigs.Configuration.LimitMuteBannersToTarget;
        _originalMuteTarget = AppConfigs.Configuration.MuteRecordingDevice;
    }

    [TearDown]
    public void TearDown()
    {
        AppConfigs.Configuration.MuteAllMicrophones = _originalMuteAll;
        AppConfigs.Configuration.LimitMuteBannersToTarget = _originalLimitBanners;
        // Written directly to the in-memory configuration (never through the settings service),
        // so restoring it the same way never touches the machine's configuration file.
        AppConfigs.Configuration.MuteRecordingDevice = _originalMuteTarget;
    }

    /// <summary>
    ///     Fake at the toggler seam: records every per-endpoint set, fails on demand, and
    ///     answers reads from its own state map — the contract the mute-all loop composes.
    /// </summary>
    private sealed class FakeMuteToggler : IMicrophoneMuteToggler
    {
        public readonly List<(string DeviceId, bool MuteState)> SetCalls = new();
        public readonly HashSet<string> FailingEndpoints = new();
        public readonly HashSet<string> ThrowingEndpoints = new();
        public readonly Dictionary<string, bool> States = new();

        public (string Name, bool MuteState)? SetMicrophoneMuteState(string deviceId, bool muteState)
        {
            SetCalls.Add((deviceId, muteState));
            if (ThrowingEndpoints.Contains(deviceId)) throw new InvalidOperationException("endpoint lookup failed");
            if (FailingEndpoints.Contains(deviceId)) return null;

            States[deviceId] = muteState;
            return ("Fake microphone", muteState);
        }

        public (string Name, bool MuteState)? GetMuteState(string deviceId)
        {
            if (ThrowingEndpoints.Contains(deviceId)) throw new InvalidOperationException("endpoint lookup failed");
            return States.TryGetValue(deviceId, out var muted) ? ("Fake microphone", muted) : null;
        }

        public (string Name, bool MuteState)? ToggleMute(string deviceId) => null;
        public (string Name, bool MuteState)? SetConfiguredMuteState(bool muteState, string deviceId) => null;
    }

    /// <summary>
    ///     An active capture endpoint. <see cref="DeviceFullInfo.IsMuted" /> mirrors the cached
    ///     endpoint-volume state and is driven by OS notifications in production; it is set
    ///     directly here, like the cached lister would have it.
    /// </summary>
    private static DeviceFullInfo CaptureEndpoint(string id, string name, bool isMuted)
    {
        var device = new DeviceFullInfo(name, id, EDataFlow.eCapture, "icon", EDeviceState.Active, false);
        typeof(DeviceFullInfo).GetProperty(nameof(DeviceFullInfo.IsMuted))!.SetValue(device, isMuted);
        return device;
    }

    private static (DeviceService DeviceService, ErrorEvents ErrorEvents, List<Exception> Errors) ComposeDeviceService(
        FakeAudioDeviceLister lister, FakeMuteToggler toggler)
    {
        var errorEvents = new ErrorEvents();
        var errors = new List<Exception>();
        errorEvents.ErrorTriggered += (_, @event) => errors.Add(@event.Exception);
        var settingsService = new SettingsService(errorEvents, new HotkeyRegistry());
        var deviceService = new DeviceService(lister, errorEvents, settingsService, settingsService, new NotificationSettingsService(), toggler);
        return (deviceService, errorEvents, errors);
    }

    private static void FireMuteEvent(FakeAudioDeviceLister lister, DeviceFullInfo device, bool isMuted, bool wasMuted) =>
        lister.DeviceVolumeChangedSubject.OnNext(new DeviceVolumeChangedPayload(
            device, new VolumeChangedEventArgs(50, 50, isMuted, wasMuted)));

    [Test]
    public void ToggleMute_WithAnyUnmutedEndpoint_MutesEveryActiveEndpoint()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: true);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var toggler = new FakeMuteToggler { States = { [FirstMicId] = true, [SecondMicId] = false } };
        var (deviceService, _, errors) = ComposeDeviceService(lister, toggler);

        var result = deviceService.ToggleMicrophoneMute();

        result.Should().NotBeNull();
        result!.Value.DeviceName.Should().Be(AllMicrophonesLabel);
        result.Value.IsMuted.Should().BeTrue("one unmuted endpoint makes the press mute everything (any-hot-is-hot)");
        toggler.SetCalls.Should().BeEquivalentTo(new[] { (FirstMicId, true), (SecondMicId, true) });
        errors.Should().BeEmpty();
    }

    [Test]
    public void ToggleMute_WithAllEndpointsMuted_UnmutesEveryActiveEndpoint()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: true);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: true);
        using var lister = new FakeAudioDeviceLister(first, second);
        var toggler = new FakeMuteToggler { States = { [FirstMicId] = true, [SecondMicId] = true } };
        var (deviceService, _, errors) = ComposeDeviceService(lister, toggler);

        var result = deviceService.ToggleMicrophoneMute();

        result.Should().NotBeNull();
        result!.Value.IsMuted.Should().BeFalse("every endpoint was already muted, so the press unmutes them all");
        toggler.SetCalls.Should().BeEquivalentTo(new[] { (FirstMicId, false), (SecondMicId, false) });
        errors.Should().BeEmpty();
    }

    [Test]
    public void ToggleMute_WhenTheCacheIsStale_FollowsTheLiveEndpointStates()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        // The lister cache still says "all muted" (the OS notification has not been handled
        // yet), but the live read sees one unmuted endpoint: the direction must follow the
        // live state, not the stale snapshot.
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: true);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: true);
        using var lister = new FakeAudioDeviceLister(first, second);
        var toggler = new FakeMuteToggler { States = { [FirstMicId] = true, [SecondMicId] = false } };
        var (deviceService, _, errors) = ComposeDeviceService(lister, toggler);

        var result = deviceService.ToggleMicrophoneMute();

        result.Should().NotBeNull();
        toggler.SetCalls.Should().BeEquivalentTo(new[] { (FirstMicId, true), (SecondMicId, true) },
            "the live unmuted endpoint wins over the all-muted cache, so the press mutes everything");
        errors.Should().BeEmpty();
    }

    [Test]
    public void ToggleMute_WhenTheCacheIsStaleInReverse_UnmutesEverything()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        // The lister cache says "all live", the endpoints are actually all muted: the press
        // must unmute them instead of muting again.
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: false);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var toggler = new FakeMuteToggler { States = { [FirstMicId] = true, [SecondMicId] = true } };
        var (deviceService, _, errors) = ComposeDeviceService(lister, toggler);

        var result = deviceService.ToggleMicrophoneMute();

        result.Should().NotBeNull();
        toggler.SetCalls.Should().BeEquivalentTo(new[] { (FirstMicId, false), (SecondMicId, false) },
            "the live all-muted state wins over the stale all-live cache, so the press unmutes everything");
        errors.Should().BeEmpty();
    }

    [Test]
    public void ToggleMute_WithoutActiveEndpoints_RaisesTheApplicationError()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        using var lister = new FakeAudioDeviceLister();
        var toggler = new FakeMuteToggler();
        var (deviceService, _, errors) = ComposeDeviceService(lister, toggler);

        deviceService.ToggleMicrophoneMute().Should().BeNull("no capture endpoint exists to act on");
        errors.Should().HaveCount(1);
        toggler.SetCalls.Should().BeEmpty();
    }

    [Test]
    public void ToggleMute_WhenNoEndpointCanBeChanged_RaisesTheApplicationError()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: false);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var toggler = new FakeMuteToggler { FailingEndpoints = { FirstMicId, SecondMicId } };
        var (deviceService, _, errors) = ComposeDeviceService(lister, toggler);

        deviceService.ToggleMicrophoneMute().Should().BeNull("a press that changed nothing is a failure");
        errors.Should().HaveCount(1);
        toggler.SetCalls.Should().HaveCount(2, "every endpoint is attempted before the press is declared failed");
    }

    [Test]
    public void ToggleMute_WithOneFailingEndpoint_StillMutesTheOthers()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: false);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var toggler = new FakeMuteToggler { FailingEndpoints = { FirstMicId } };
        var (deviceService, _, errors) = ComposeDeviceService(lister, toggler);

        var result = deviceService.ToggleMicrophoneMute();

        result.Should().NotBeNull("the failing endpoint is skipped, the press still succeeds");
        result!.Value.IsMuted.Should().BeFalse("the unreadable endpoint counts as unmuted: the verdict never claims more than what was confirmed");
        toggler.SetCalls.Should().BeEquivalentTo(new[] { (FirstMicId, true), (SecondMicId, true) });
        errors.Should().BeEmpty("a partial failure is logged, not raised");
    }

    [Test]
    public void ToggleMute_WhenOneEndpointThrows_StillMutesTheOthers()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: false);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var toggler = new FakeMuteToggler { ThrowingEndpoints = { FirstMicId } };
        var (deviceService, _, errors) = ComposeDeviceService(lister, toggler);

        // A throwing device lookup on one endpoint must not abort the whole action.
        var result = deviceService.ToggleMicrophoneMute();

        result.Should().NotBeNull("the throwing endpoint is logged and skipped, the press still succeeds");
        result!.Value.IsMuted.Should().BeFalse("the unreadable endpoint counts as unmuted: the verdict never claims more than what was confirmed");
        toggler.SetCalls.Should().BeEquivalentTo(new[] { (FirstMicId, true), (SecondMicId, true) },
            "every endpoint is attempted even after one threw");
        errors.Should().BeEmpty("the press changed an endpoint, so no application error is raised");
    }

    [Test]
    public void SetMicrophoneMuteState_WithFlagOn_SetsEveryActiveEndpoint()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: false);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var toggler = new FakeMuteToggler();
        var (deviceService, _, errors) = ComposeDeviceService(lister, toggler);

        var result = deviceService.SetMicrophoneMuteState(true);

        result.Should().NotBeNull();
        result!.Value.DeviceName.Should().Be(AllMicrophonesLabel);
        result.Value.IsMuted.Should().BeTrue();
        toggler.SetCalls.Should().BeEquivalentTo(new[] { (FirstMicId, true), (SecondMicId, true) });
        errors.Should().BeEmpty();
    }

    [Test]
    public void GetMicrophoneMuteState_WithFlagOn_ReportsTheListerAggregate()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: true);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var (deviceService, _, errors) = ComposeDeviceService(lister, new FakeMuteToggler());

        var result = deviceService.GetMicrophoneMuteState();

        result.Should().NotBeNull();
        result!.Value.DeviceName.Should().Be(AllMicrophonesLabel);
        result.Value.IsMuted.Should().BeFalse("any unmuted endpoint keeps the aggregate live (tray-icon decision D5)");
        errors.Should().BeEmpty();
    }

    [Test]
    public void GetMicrophoneMuteStateLive_WithFlagOn_ReportsTheLiveEndpointStates()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        // The lister cache says every endpoint is muted, but a state change made outside the
        // app has not reached it: only the live reads see the unmuted endpoint.
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: true);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: true);
        using var lister = new FakeAudioDeviceLister(first, second);
        var toggler = new FakeMuteToggler { States = { [FirstMicId] = true, [SecondMicId] = false } };
        var (deviceService, _, _) = ComposeDeviceService(lister, toggler);

        deviceService.GetMicrophoneMuteState()!.Value.IsMuted.Should().BeTrue(
            "the display-grade read keeps using the lister cache the tray icon repaints on (ADR §6.4)");
        deviceService.GetMicrophoneMuteState()!.Value.DeviceName.Should().Be(AllMicrophonesLabel);

        var live = deviceService.GetMicrophoneMuteStateLive();
        live.Should().NotBeNull();
        live!.Value.DeviceName.Should().Be(AllMicrophonesLabel);
        live.Value.IsMuted.Should().BeFalse(
            "the decision-grade read (IPC MicrophoneStateRequest / CLI toggle direction) judges live endpoint states, so a stale cache can neither flip the toggle direction nor make a mute request look redundant");
    }

    [Test]
    public void GetMicrophoneMuteStateLive_WithFlagOn_WithoutEndpoints_ReturnsNull()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        using var lister = new FakeAudioDeviceLister();
        var (deviceService, _, _) = ComposeDeviceService(lister, new FakeMuteToggler());

        deviceService.GetMicrophoneMuteStateLive().Should().BeNull("no capture endpoint means no microphone to report");
    }

    [Test]
    public void GetMicrophoneMuteState_WithFlagOn_WithoutEndpoints_ReturnsNull()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        using var lister = new FakeAudioDeviceLister();
        var (deviceService, _, _) = ComposeDeviceService(lister, new FakeMuteToggler());

        deviceService.GetMicrophoneMuteState().Should().BeNull("no capture endpoint means no microphone to report");
    }

    [Test]
    public void MuteEvents_WithFlagOn_RaiseTheTrackedEventForEveryEndpoint()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: false);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var (deviceService, _, _) = ComposeDeviceService(lister, new FakeMuteToggler());
        deviceService.SubscribeAudioDeviceEvents();

        var tracked = new List<(string DeviceId, bool IsMuted)>();
        deviceService.DefaultMicMuteChanged += (_, args) => tracked.Add((args.DeviceId, args.IsMuted));

        FireMuteEvent(lister, first, isMuted: true, wasMuted: false);
        FireMuteEvent(lister, second, isMuted: true, wasMuted: false);

        tracked.Should().BeEquivalentTo(new[] { (FirstMicId, true), (SecondMicId, true) },
            "mute-all widens the tracked set to every active capture endpoint so the tray icon repaints per endpoint (ADR §6.4)");
    }

    [Test]
    public void MuteEvents_WithFlagOff_KeepTheSingleTargetTracking()
    {
        AppConfigs.Configuration.MuteAllMicrophones = false;
        // Pin the mute target to a second fake endpoint so the test owns the resolution: the
        // machine's persisted target must not be consulted (a name match would track this
        // event's endpoint, an unresolvable one would heal and save the configuration, and no
        // stored target at all would fall back to a real default-input COM lookup). An
        // exact-id target resolves against the fake lister without healing or saving.
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: false);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var (deviceService, _, _) = ComposeDeviceService(lister, new FakeMuteToggler());
        deviceService.SubscribeAudioDeviceEvents();
        AppConfigs.Configuration.MuteRecordingDevice = new DeviceInfo("Second microphone", SecondMicId, EDataFlow.eCapture, false, DateTime.UtcNow);

        var tracked = new List<string>();
        deviceService.DefaultMicMuteChanged += (_, args) => tracked.Add(args.DeviceId);

        FireMuteEvent(lister, first, isMuted: true, wasMuted: false);

        tracked.Should().BeEmpty("a non-tracked endpoint must not repaint the mute-state icon");
    }

    [Test]
    public void MuteEvents_WithFlagOnAndBannersLimited_KeepOneInScopeNotificationPerMicrophone()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        AppConfigs.Configuration.LimitMuteBannersToTarget = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: false);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var (deviceService, _, _) = ComposeDeviceService(lister, new FakeMuteToggler());
        deviceService.SubscribeAudioDeviceEvents();

        var pending = new List<DeviceService.MuteNotificationRequestEventArgs>();
        deviceService.MuteNotificationPending += (_, args) => pending.Add(args);

        FireMuteEvent(lister, first, isMuted: true, wasMuted: false);
        FireMuteEvent(lister, second, isMuted: true, wasMuted: false);

        pending.Should().HaveCount(2, "one pending notification per microphone: the bootstrapper forwards each of them to NotifyMuteChanged");
        pending.Select(args => args.DeviceId).Should().BeEquivalentTo(new[] { FirstMicId, SecondMicId });
        pending.Should().OnlyContain(args => args.IsBannerInScope,
            "mute-all overrides the banner limit so every muted microphone keeps its banner (ADR decision D3)");
    }

    [Test]
    public void GetInScopeMutedMicrophones_WithFlagOnAndBannersLimited_ReturnsEveryActiveEndpoint()
    {
        AppConfigs.Configuration.MuteAllMicrophones = true;
        AppConfigs.Configuration.LimitMuteBannersToTarget = true;
        var first = CaptureEndpoint(FirstMicId, "First microphone", isMuted: true);
        var second = CaptureEndpoint(SecondMicId, "Second microphone", isMuted: false);
        using var lister = new FakeAudioDeviceLister(first, second);
        var (deviceService, _, _) = ComposeDeviceService(lister, new FakeMuteToggler());

        var inScope = deviceService.GetInScopeMutedMicrophones();

        inScope.Select(microphone => microphone.Id).Should().BeEquivalentTo(new[] { FirstMicId, SecondMicId },
            "the persistent-banner reconcile feed covers every active capture endpoint under mute-all, even with the limit on (ADR decision D3)");
        inScope.First(microphone => microphone.Id == FirstMicId).IsMuted.Should().BeTrue();
        inScope.First(microphone => microphone.Id == SecondMicId).IsMuted.Should().BeFalse();
    }
}
