using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using System.Reactive.Subjects;
using System.Threading;

using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Collection;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Profile;
using SoundSwitch.Framework.Audio.Lister;
using SoundSwitch.Model;
using SoundSwitch.Services;
using SoundSwitch.UI.Component;

namespace SoundSwitch.Tests;

/// <summary>
///     Shared <see cref="IDeviceService" /> fake for tests that need a device service
///     collaborator without audio infrastructure (the ADR's fake seam: interfaces stay
///     the standard test double, now composed with the real service classes too).
/// </summary>
public class FakeDeviceService : IDeviceService
{
    public DeviceCollection<DeviceInfo> SelectedDevices => null;
    public IEnumerable<DeviceFullInfo> AvailablePlaybackDevices { get; } = Array.Empty<DeviceFullInfo>();
    public IEnumerable<DeviceFullInfo> AvailableRecordingDevices { get; } = Array.Empty<DeviceFullInfo>();

#pragma warning disable CS0067
    public event EventHandler<DeviceListChanged> SelectedDeviceChanged;
    public event EventHandler<DeviceDefaultChangedEvent> DefaultDeviceChanged;
    public event EventHandler<MicrophoneMuteChangedEventArgs> DefaultMicMuteChanged;
    public event EventHandler MuteTargetChanged;
#pragma warning restore CS0067

    public bool SelectDevice(DeviceFullInfo device) => false;
    public bool UnselectDevice(DeviceFullInfo device) => false;
    public bool SetActiveDevice(DeviceInfo device) => false;
    public bool CycleActiveDevice(EDataFlow type) => false;
    public (string DeviceName, bool IsMuted)? ToggleMicrophoneMute() => MicrophoneMuteState;

    /// <summary>State returned by <see cref="GetMicrophoneMuteState" />; null keeps the "no microphone" behaviour.</summary>
    public (string DeviceName, bool IsMuted)? MicrophoneMuteState { get; set; }

    public (string DeviceName, bool IsMuted)? GetMicrophoneMuteState() => MicrophoneMuteState;

    /// <summary>Decision-grade read: tests drive this directly, so it shares the display state by default.</summary>
    public (string DeviceName, bool IsMuted)? GetMicrophoneMuteStateLive() => MicrophoneMuteState;
    public (string DeviceName, bool IsMuted)? SetMicrophoneMuteState(bool muteState) => MicrophoneMuteState;

    /// <summary>Per-endpoint set calls recorded for tests that drive a per-mic path (e.g. banner clicks).</summary>
    public readonly List<(string DeviceId, bool MuteState)> SetMicrophoneMuteStateCalls = new();

    public (string DeviceName, bool IsMuted)? SetMicrophoneMuteState(string deviceId, bool muteState)
    {
        SetMicrophoneMuteStateCalls.Add((deviceId, muteState));
        return null;
    }
}

/// <summary>
///     Shared <see cref="IAppInfrastructure" /> fake for tests that compose the real
///     services with fakes over the interfaces (the ADR's tested seam).
/// </summary>
public class FakeInfrastructure : IAppInfrastructure
{
    public TrayIcon TrayIcon => null;
    public IAudioDeviceLister AudioDeviceLister => null;
    public ProfileManager ProfileManager => null;
    public AppSoundLockManager AppSoundLockManager => null;

#pragma warning disable CS0067
    public event EventHandler<ExceptionEvent> ErrorTriggered;
#pragma warning restore CS0067
}

/// <summary>
///     In-memory <see cref="IAudioDeviceLister" /> over a fixed device set, so the shared
///     active-device usability checks can run without audio infrastructure. Devices are filtered
///     by flow and by <see cref="DeviceFullInfo.State" /> like the cached lister's snapshot.
/// </summary>
public class FakeAudioDeviceLister : IAudioDeviceLister
{
    private readonly IReadOnlyList<DeviceFullInfo> _devices;
    private readonly Subject<DefaultDevicePayload> _defaultDeviceChanged = new();
    private readonly Subject<DeviceVolumeChangedPayload> _deviceVolumeChanged = new();
    private readonly Subject<Unit> _deviceListRefreshed = new();

    public FakeAudioDeviceLister(params DeviceFullInfo[] devices) => _devices = devices;

    public bool Refreshing => false;
    public IObservable<DefaultDevicePayload> DefaultDeviceChanged => _defaultDeviceChanged;
    public IObservable<DeviceVolumeChangedPayload> DeviceVolumeChanged => _deviceVolumeChanged;

    /// <summary>Push endpoint-volume events through the observable, like the cached lister's OS callbacks would.</summary>
    public Subject<DeviceVolumeChangedPayload> DeviceVolumeChangedSubject => _deviceVolumeChanged;

    public IObservable<Unit> DeviceListRefreshed => _deviceListRefreshed;

    public void Refresh(CancellationToken token) { }

    public DeviceReadOnlyCollection<DeviceFullInfo> GetDevices(EDataFlow type, EDeviceState state) =>
        new(_devices.Where(device => device.Type == type && state.HasFlag(device.State)), type);

    public void ProcessDeviceUpdates(IEnumerable<DeviceChangedEvent> deviceChangedEvents) { }

    public void Dispose()
    {
        _defaultDeviceChanged.Dispose();
        _deviceVolumeChanged.Dispose();
        _deviceListRefreshed.Dispose();
    }
}

