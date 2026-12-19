/********************************************************************
 * Copyright (C) 2015 Jeroen Pelgrims
 * Copyright (C) 2015-2024 Antoine Aflalo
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
using System.Linq;
using System.Reactive.Linq;

using Serilog;

using SoundSwitch.Audio.Manager;
using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Collection;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Audio.Microphone;
using SoundSwitch.Framework.Configuration;
using SoundSwitch.Framework.DeviceCyclerManager;
using SoundSwitch.Framework.Telemetry;
using SoundSwitch.Framework.WinApi;
using SoundSwitch.Localization;
using SoundSwitch.Services;

namespace SoundSwitch.Model;

/// <summary>
///     Audio device operations: selection, cycling, microphone mute control, the
///     mute-target resolution chain and the persistent mute-banner reconcile.
///     Extracted from the AppModel.DeviceService and AppModel.AppSettings partials;
///     owns the state previously shared across them.
/// </summary>
public class DeviceService : IDeviceService
{
    private readonly ErrorEvents _errorEvents;
    private readonly IAudioDeviceLister _audioDeviceLister;
    private readonly DeviceCyclerManager _deviceCyclerManager;
    private readonly IMicrophoneMuteToggler _microphoneMuteToggler;

    private bool _initialized;
    private DeviceCollection<DeviceInfo> _selectedDevices;

    // The default capture endpoint is resolved with a COM call; microphone mute events are
    // frequent, so cache it and invalidate whenever the default or the device list changes.
    // Invalidation and publication share this lock so a lookup that started before an event
    // cannot publish the former default after the cache was invalidated.
    private readonly object _defaultMuteDeviceIdLock = new();
    private string _defaultMuteDeviceId;
    private bool _defaultMuteDeviceIdValid;

    public DeviceService(IAudioDeviceLister audioDeviceLister,
        ErrorEvents errorEvents,
        IAppSettings appSettings,
        SettingsService settingsService,
        NotificationSettingsService notificationSettingsService,
        IMicrophoneMuteToggler microphoneMuteToggler = null)
    {
        _audioDeviceLister = audioDeviceLister;
        _errorEvents = errorEvents;
        _deviceCyclerManager = new DeviceCyclerManager(appSettings, this, _audioDeviceLister);
        // The toggler is audio-COM machinery: default to the real one, and let tests inject a
        // fake so the mute-all semantics run without any audio endpoint.
        _microphoneMuteToggler = microphoneMuteToggler ?? new MicrophoneMuteToggler(AudioSwitcher.Instance);

        // The settings services are built before the device service (they are usable before
        // the startup sequence runs) and ask it — the reconcile owner — to react to
        // mute-banner-relevant changes. Same reaction points and order as the
        // pre-refactor setters.
        settingsService.MuteRecordingDeviceChanged += (_, _) =>
        {
            RefreshMicrophoneMuteBanners();
            MuteTargetChanged?.Invoke(this, EventArgs.Empty);
        };
        settingsService.LimitMuteBannersToTargetChanged += (_, _) => RefreshMicrophoneMuteBanners();
        // Mute-all widens the tracked set to every active capture endpoint: the banner scope
        // changes (reconcile) and the mute-state tray icon must re-read its aggregate state.
        settingsService.MuteAllMicrophonesChanged += (_, _) =>
        {
            RefreshMicrophoneMuteBanners();
            MuteTargetChanged?.Invoke(this, EventArgs.Empty);
        };
        notificationSettingsService.MuteBannerReconciliationRequested += (_, _) => RefreshMicrophoneMuteBanners();
    }

    public DeviceCollection<DeviceInfo> SelectedDevices
    {
        get
        {
            if (_selectedDevices != null)
                return _selectedDevices;

            return _selectedDevices = new DeviceCollection<DeviceInfo>(AppConfigs.Configuration.SelectedDevices.OrderBy(info => info.DiscoveredAt));
        }
    }

    public IEnumerable<DeviceFullInfo> AvailablePlaybackDevices => GetSelectedActiveDevices(EDataFlow.eRender);

    public IEnumerable<DeviceFullInfo> AvailableRecordingDevices => GetSelectedActiveDevices(EDataFlow.eCapture);

    /// <summary>
    /// The devices the user can select, as listed in the settings.
    /// </summary>
    private DeviceReadOnlyCollection<DeviceFullInfo> GetSelectableDevices(EDataFlow type) =>
        _audioDeviceLister.GetDevices(type, EDeviceState.Active | EDeviceState.Unplugged);

    /// <summary>
    /// Resolve the selection before filtering on the state: an unplugged selected device must not
    /// resolve by name to an identical unit that is active but not selected.
    /// </summary>
    private IEnumerable<DeviceFullInfo> GetSelectedActiveDevices(EDataFlow type) =>
        GetSelectableDevices(type).IntersectWith(SelectedDevices).Where(device => device.State == EDeviceState.Active);

    public event EventHandler<DeviceListChanged> SelectedDeviceChanged;
    public event EventHandler<DeviceDefaultChangedEvent> DefaultDeviceChanged;
    public event EventHandler<MicrophoneMuteChangedEventArgs> DefaultMicMuteChanged;
    public event EventHandler MuteTargetChanged;

    /// <summary>
    ///     A microphone mute change is pending notification. The composition root wires
    ///     this to the notification manager, which applies the banner-mode and
    ///     readiness guards and raises the notification — preserving the pre-refactor
    ///     guard-then-log-then-notify order on the same thread.
    /// </summary>
    internal event EventHandler<MuteNotificationRequestEventArgs> MuteNotificationPending;

    /// <summary>
    ///     The persistent mute banners need a reconcile. The composition root wires this
    ///     to the notification manager's <c>SyncMuteBanners</c>, pairing it with this
    ///     service's scoped-microphone reader.
    /// </summary>
    internal event EventHandler MuteBannersSyncRequested;

    /// <summary>
    ///     Subscribes the device lister's event streams. Called at the exact
    ///     pre-refactor point of the startup sequence (InitializeMain).
    /// </summary>
    internal void SubscribeAudioDeviceEvents()
    {
        _audioDeviceLister.DefaultDeviceChanged.Subscribe((@event) =>
        {
            if (@event.Role == ERole.eCommunications && @event.Device.Type == EDataFlow.eCapture)
            {
                lock (_defaultMuteDeviceIdLock)
                    _defaultMuteDeviceIdValid = false;
            }

            // Refresh on every communications-input change: with a configured target that is
            // available the result is unchanged, and when it is unavailable the mute action falls
            // back to the default input, whose banners must follow the new default.
            if (_initialized && AppConfigs.Configuration.LimitMuteBannersToTarget &&
                @event.Role == ERole.eCommunications && @event.Device.Type == EDataFlow.eCapture)
                RefreshMicrophoneMuteBanners();

            DefaultDeviceChanged?.Invoke(this, new DeviceDefaultChangedEvent(@event.Device, @event.Role));
        });

        // Device arrival/removal changes which microphone the configured target resolves to
        // (and whether it resolves at all), so reconcile the persistent mute banners too.
        _audioDeviceLister.DeviceListRefreshed.Subscribe(_ =>
        {
            lock (_defaultMuteDeviceIdLock)
                _defaultMuteDeviceIdValid = false;
            if (_initialized)
                RefreshMicrophoneMuteBanners();
            // Arrival/removal can also change which microphone the mute actions target;
            // the mute-state tray icon re-reads the live state to follow it.
            MuteTargetChanged?.Invoke(this, EventArgs.Empty);
        });

        // Subscribe to volume change events for microphones
        _audioDeviceLister.DeviceVolumeChanged
            .Where(payload =>
                // Only listen for recording devices (microphones)
                payload.Device.Type == EDataFlow.eCapture &&
                // Only care about mute changes
                payload.MuteChanged)
            .Subscribe(HandleMicrophoneMuteChanged);
    }

    #region Selected devices

    /// <summary>
    /// Add the device to the Selected device list
    /// </summary>
    /// <param name="device"></param>
    /// <returns></returns>
    public bool SelectDevice(DeviceFullInfo device)
    {
        try
        {
            //Dont add device already selected
            if (SelectedDevices.Contains(device))
            {
                return false;
            }

            device.DiscoveredAt = DateTime.UtcNow;
            SelectedDevices.Add(device);
            AppConfigs.Configuration.SelectedDevices = SelectedDevices.ToHashSet();
        }
        catch (ArgumentException)
        {
            return false;
        }

        SelectedDeviceChanged?.Invoke(this, new DeviceListChanged(SelectedDevices, device.Type));
        AppConfigs.Configuration.Save();

        return true;
    }

    /// <summary>
    /// Remove the device from the Selected device list
    /// </summary>
    /// <param name="device"></param>
    /// <returns></returns>
    public bool UnselectDevice(DeviceFullInfo device)
    {
        bool result;
        try
        {
            result = SelectedDevices.RemoveResolvingTo(device, GetSelectableDevices(device.Type));
            AppConfigs.Configuration.SelectedDevices = SelectedDevices.ToHashSet();
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (result)
        {
            SelectedDeviceChanged?.Invoke(this,
                new DeviceListChanged(SelectedDevices, device.Type));
            AppConfigs.Configuration.Save();
        }

        return result;
    }

    #endregion

    /// <summary>
    /// Handles microphone mute state changes and triggers appropriate notifications
    /// </summary>
    /// <param name="payload">The volume changed payload</param>
    private void HandleMicrophoneMuteChanged(DeviceVolumeChangedPayload payload)
    {
        var muteAll = AppConfigs.Configuration.MuteAllMicrophones;
        // Mute-all tracking and the banner scope don't use the target id: skip the resolution so
        // a dormant stored target neither logs fallback warnings nor heals/saves config on every
        // endpoint event. Both consumers below short-circuit on the flag before touching the id.
        var muteTargetId = muteAll ? null : GetConfiguredOrDefaultMuteDeviceId();

        // The mute-state tray icon keys off the tracked microphone. In mute-all mode every
        // active capture endpoint is tracked: each event re-reads the aggregate "all muted?"
        // state, so the icon settles on the final state after the last endpoint's event.
        // Raise independently of the banner scope below.
        if (muteAll || IsTrackedMuteDevice(payload.Device.Id, muteTargetId))
        {
            DefaultMicMuteChanged?.Invoke(this, new MicrophoneMuteChangedEventArgs(payload.Device.Id, payload.Device.NameClean, payload.IsMuted));
        }

        // The "only selected input" option limits mute banners; sound and toast
        // notifications keep reporting every microphone. The scope verdict is resolved
        // here and the notification manager applies it together with its banner-mode
        // check — the same two conditions the pre-refactor guard evaluated.
        MuteNotificationPending?.Invoke(this, new MuteNotificationRequestEventArgs(
            payload.Device.Id,
            GetMicrophoneBannerName(payload.Device),
            payload.WasMuted,
            payload.IsMuted,
            IsMuteBannerInScope(payload.Device.Id, muteTargetId)));
    }

    /// <summary>
    ///     A microphone mute change to be rendered as a notification, with the
    ///     banner-scope verdict already resolved by the device service.
    /// </summary>
    internal sealed class MuteNotificationRequestEventArgs(string deviceId, string microphoneName, bool wasMuted, bool isMuted, bool isBannerInScope) : EventArgs
    {
        public string DeviceId { get; } = deviceId;
        public string MicrophoneName { get; } = microphoneName;
        public bool WasMuted { get; } = wasMuted;
        public bool IsMuted { get; } = isMuted;
        public bool IsBannerInScope { get; } = isBannerInScope;
    }

    internal static string GetMicrophoneBannerName(DeviceInfo device)
    {
        // FriendlyName is populated when NameClean parses the endpoint name.
        _ = device.NameClean;
        return device.FriendlyName;
    }

    /// <summary>
    /// Resolves the configured mute target against the currently active devices.
    /// Endpoint ids are not stable (driver updates and re-enumeration change them), so the
    /// stored device is matched by exact id, then stable instance path, then unique name.
    /// </summary>
    /// <returns>The active device, or null when no target is configured or it is unavailable.</returns>
    private DeviceFullInfo? ResolveMuteTarget()
    {
        var stored = AppConfigs.Configuration.MuteRecordingDevice;
        if (stored == null || _audioDeviceLister == null) return null;

        var resolved = DeviceResolver.Resolve(stored, _audioDeviceLister);
        if (resolved == null) return null;
        // Heal the stored snapshot when the endpoint id or name changed (e.g. after a driver
        // update), so the next lookup stays exact. Write the config directly to avoid
        // re-entering the banner reconcile from the property setter.
        if (!string.Equals(resolved.Id, stored.Id, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(resolved.NameClean, stored.NameClean, StringComparison.Ordinal))
        {
            Log.Information("Mute microphone {OldDevice} re-resolved to {NewDevice}", stored.NameClean, resolved.NameClean);
#pragma warning disable CS0618 // Type or member is obsolete
            AppConfigs.Configuration.MuteRecordingDevice = new DeviceInfo(resolved.Name, resolved.Id, resolved.Type, resolved.IsUsb, DateTime.UtcNow);
#pragma warning restore CS0618 // Type or member is obsolete
            AppConfigs.Configuration.Save();
        }

        return resolved;
    }

    /// <summary>
    /// Resolves the recording endpoint controlled by the mute action. Falls back to the
    /// Windows default input when no target is configured or the configured device is gone;
    /// the selection itself is kept so the device is used again once it comes back.
    /// </summary>
    private string GetConfiguredOrDefaultMuteDeviceId()
    {
        var target = ResolveMuteTarget();
        if (target != null) return target.Id;

        var stored = AppConfigs.Configuration.MuteRecordingDevice;
        if (stored != null)
        {
            Log.Warning("Configured mute microphone {DeviceName} ({DeviceId}) is unavailable; using the Windows default input",
                stored.NameClean, stored.Id);
        }

        return GetDefaultMuteDeviceId();
    }

    /// <summary>
    /// Cached id of the Windows default communication input. Caching avoids a blocking COM
    /// lookup on every microphone mute event; the cache is invalidated on default-device and
    /// device-list changes.
    /// </summary>
    private string GetDefaultMuteDeviceId()
    {
        lock (_defaultMuteDeviceIdLock)
        {
            if (_defaultMuteDeviceIdValid) return _defaultMuteDeviceId;

            using var defaultInput = AudioSwitcher.Instance.GetDefaultAudioDevice(EDataFlow.eCapture, ERole.eCommunications);
            _defaultMuteDeviceId = defaultInput?.Id;
            _defaultMuteDeviceIdValid = true;
            return _defaultMuteDeviceId;
        }
    }

    /// <summary>
    /// Whether mute banners may be shown for the given recording endpoint. Mute-all mode puts
    /// every endpoint in scope: the user opted into covering everything, so the per-microphone
    /// banners must not be suppressed by the single-target limit (ADR decision D3).
    /// </summary>
    private bool IsMuteBannerInScope(string deviceId, string targetId)
    {
        if (AppConfigs.Configuration.MuteAllMicrophones) return true;
        if (!AppConfigs.Configuration.LimitMuteBannersToTarget) return true;

        return IsTrackedMuteDevice(deviceId, targetId);
    }

    /// <summary>
    /// Whether the given endpoint is the resolved mute target. Endpoint ids are matched
    /// case-insensitively, like every other device-id resolution.
    /// </summary>
    internal static bool IsTrackedMuteDevice(string deviceId, string targetId) =>
        !string.IsNullOrEmpty(targetId) &&
        string.Equals(deviceId, targetId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reconciles the persistent mute banners with the current mute target and banner scope:
    /// banners for microphones that left the scope are dismissed and in-scope microphones
    /// whose current state uses Persistent get their banner back.
    /// </summary>
    internal void RefreshMicrophoneMuteBanners()
    {
        if (!_initialized) return;

        MuteBannersSyncRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     The in-scope microphones and their current mute states. Read when the UI thread
    ///     applies a banner reconcile — same reads, comment and ordering rationale as the
    ///     pre-refactor reconcile lambda.
    /// </summary>
    internal IReadOnlyCollection<(string Id, string Name, bool IsMuted)> GetInScopeMutedMicrophones()
    {
        // Mute-all mode scopes the banners to every active capture endpoint, exactly like the
        // unlimited scope: the flag overrides the single-target limit so the reconcile feed
        // keeps one banner per microphone (ADR decision D3).
        var limitToTarget = !AppConfigs.Configuration.MuteAllMicrophones &&
                            AppConfigs.Configuration.LimitMuteBannersToTarget;
        var targetId = limitToTarget ? GetConfiguredOrDefaultMuteDeviceId() : null;
        // Read the lister's cached states on the UI thread when applying the refresh.
        // Capturing them before dispatch could overwrite a newer live mute event.
        return _audioDeviceLister.GetDevices(EDataFlow.eCapture, EDeviceState.Active)
            .Where(device => IsMuteBannerInScope(device.Id, targetId))
            .Select(device => (device.Id, GetMicrophoneBannerName(device), device.IsMuted))
            .ToList();
    }

    #region Microphone control

    /// <summary>
    /// Toggles the configured mute microphone's state, or the Windows default input. In
    /// mute-all mode it toggles every active capture endpoint at once.
    /// </summary>
    /// <remarks>
    /// If no default microphone is found or the operation fails, the method raises the application error event and logs an error; on success it logs the new mute state.
    /// </remarks>
    public (string DeviceName, bool IsMuted)? ToggleMicrophoneMute()
    {
        if (AppConfigs.Configuration.MuteAllMicrophones)
            return ToggleAllMicrophonesMute();

        var result = _microphoneMuteToggler.ToggleMute(GetConfiguredOrDefaultMuteDeviceId());
        if (result == null)
        {
            _errorEvents.Raise(new Exception("No mic found or unable to toggle mute state"));
            Log.Error("No mic found or unable to toggle mute state");
        }
        else
        {
            Log.Information("Microphone {DeviceName} mute state is now {IsMuted}", result.Value.Name, result.Value.MuteState);
        }

        return result;
    }

    /// <summary>
    /// Toggles the mute-all action over every active capture endpoint (ADR
    /// docs/design/mute-target/2026-12-06-mute-all-microphones.md §6.2).
    /// </summary>
    /// <remarks>
    /// Any-hot-is-hot: a press mutes every endpoint when any of them is live, and unmutes them
    /// all once every endpoint is muted. Each changed endpoint still fires its own
    /// per-microphone notification through the regular volume-event path.
    /// </remarks>
    private (string DeviceName, bool IsMuted)? ToggleAllMicrophonesMute()
    {
        var endpoints = GetActiveCaptureEndpoints();
        if (endpoints.Count == 0)
        {
            _errorEvents.Raise(new Exception("No mic found or unable to toggle mute state"));
            Log.Error("No active capture endpoint found for the mute-all action");
            return null;
        }

        // Direction from live reads, not the lister cache: the cached IsMuted only updates when
        // the asynchronous OS volume notification is handled, so a press landing inside that
        // window would pick the wrong direction. Unreadable endpoints count as unmuted.
        var anyUnmuted = endpoints.Any(endpoint => ReadEndpointMuted(endpoint) != true);
        return SetAllMicrophonesMuteState(anyUnmuted);
    }

    /// <summary>
    /// Sets the mute state of every active capture endpoint — the shared body of the mute-all
    /// toggle and the mute-all set request (IPC <c>MuteRequest</c> / CLI parity).
    /// </summary>
    /// <remarks>
    /// An endpoint that cannot be changed — failing or throwing during its device lookup, which
    /// happens outside the toggler's guarded interaction — is logged and skipped; the action only
    /// fails when no endpoint changed. The result name is the localized "All microphones" label
    /// and the state is the aggregate re-read from the endpoints, never just the requested state.
    /// </remarks>
    private (string DeviceName, bool IsMuted)? SetAllMicrophonesMuteState(bool muteState)
    {
        var endpoints = GetActiveCaptureEndpoints();
        if (endpoints.Count == 0)
        {
            _errorEvents.Raise(new Exception("No mic found or unable to set mute state"));
            Log.Error("No active capture endpoint found for the mute-all action");
            return null;
        }

        var changed = 0;
        foreach (var endpoint in endpoints)
        {
            // One broken endpoint must not abort the action: it counts as unchanged and the loop
            // keeps covering the remaining microphones.
            try
            {
                if (_microphoneMuteToggler.SetMicrophoneMuteState(endpoint.Id, muteState) != null)
                {
                    changed++;
                }
                else
                {
                    Log.Warning("Couldn't {Action} capture endpoint {DeviceName} ({DeviceId}) in the mute-all action",
                        muteState ? "mute" : "unmute", GetMicrophoneBannerName(endpoint), endpoint.Id);
                }
            }
            catch (Exception exception)
            {
                Log.Warning(exception, "Couldn't {Action} capture endpoint {DeviceName} ({DeviceId}) in the mute-all action",
                    muteState ? "mute" : "unmute", GetMicrophoneBannerName(endpoint), endpoint.Id);
            }
        }

        if (changed == 0)
        {
            _errorEvents.Raise(new Exception("No mic found or unable to set mute state"));
            Log.Error("The mute-all action couldn't change any of the {Count} active capture endpoints", endpoints.Count);
            return null;
        }

        if (changed < endpoints.Count)
            Log.Warning("The mute-all action changed {Changed} of {Total} active capture endpoints", changed, endpoints.Count);

        // Aggregate by re-reading (guarded per endpoint, so one throwing lookup cannot abort the
        // verdict): the setter results echo the request, so the verdict comes from what the
        // endpoints actually report. Every enumerated endpoint must confirm mute — an unreadable
        // endpoint counts as unmuted so the verdict never claims more than what was confirmed.
        var allMuted = endpoints.All(endpoint => ReadEndpointMuted(endpoint) == true);
        Log.Information("The active capture endpoints are now {State}", allMuted ? "all muted" : "not all muted");
        return (AllMicrophonesLabel, allMuted);
    }

    /// <summary>
    /// Reads one endpoint's live mute state for the mute-all decisions, isolated so a throwing
    /// device lookup counts as unreadable instead of aborting the action.
    /// </summary>
    private bool? ReadEndpointMuted(DeviceFullInfo endpoint)
    {
        try
        {
            return _microphoneMuteToggler.GetMuteState(endpoint.Id)?.MuteState;
        }
        catch (Exception exception)
        {
            Log.Warning(exception, "Couldn't read the mute state of capture endpoint {DeviceName} ({DeviceId}) during the mute-all action",
                GetMicrophoneBannerName(endpoint), endpoint.Id);
            return null;
        }
    }

    /// <summary>
    /// The localized "All microphones" label reported as the device name of the mute-all
    /// actions — CLI/IPC responses display it, and notifications key off the device name.
    /// Read through the resource manager like every other dotted banner key.
    /// </summary>
    private static string AllMicrophonesLabel => SettingsStrings.ResourceManager.GetString("mute.target.all") ?? "mute.target.all";

    /// <summary>
    /// The active capture endpoints, materialized so the mute-all loops can't race a device
    /// list refresh.
    /// </summary>
    private List<DeviceFullInfo> GetActiveCaptureEndpoints() =>
        _audioDeviceLister.GetDevices(EDataFlow.eCapture, EDeviceState.Active).ToList();

    /// <summary>
    /// Gets the mute state of the configured mute microphone, or the Windows default input.
    /// In mute-all mode it reports the aggregate state of every active capture endpoint —
    /// from the lister cache, the cheap read the tray icon repaints on (ADR §6.4). For a
    /// decision-grade read (toggle direction, request skipping) use
    /// <see cref="GetMicrophoneMuteStateLive" />.
    /// </summary>
    /// <returns>Tuple with device name and mute state, null if no microphone found or state unavailable</returns>
    public (string DeviceName, bool IsMuted)? GetMicrophoneMuteState()
    {
        if (AppConfigs.Configuration.MuteAllMicrophones)
        {
            // The tray icon re-reads this on every repaint: read the lister's cached states —
            // the same source the banner reconcile uses — instead of a COM round-trip per endpoint.
            var endpoints = GetActiveCaptureEndpoints();
            if (endpoints.Count == 0) return null;

            return (AllMicrophonesLabel, endpoints.All(endpoint => endpoint.IsMuted));
        }

        var deviceId = GetConfiguredOrDefaultMuteDeviceId();
        var result = _microphoneMuteToggler.GetMuteState(deviceId);
        if (result == null) return null;

        // CLI/JSON clients expect the stable DeviceInfo.NameClean form (duplicate-instance
        // suffixes removed), not the raw Windows friendly name.
        var deviceName = new DeviceInfo(result.Value.Name, deviceId ?? string.Empty, EDataFlow.eCapture, false, DateTime.UtcNow).NameClean;
        return (deviceName, result.Value.MuteState);
    }

    /// <summary>
    /// Decision-grade mute state for the automation surfaces (IPC <c>MicrophoneStateRequest</c>,
    /// CLI mute): in mute-all mode the aggregate is re-read live from every active capture
    /// endpoint. The cached read the tray icon uses can lag a state change made outside the
    /// app, and a toggle direction or a "skip the request" verdict must never trust it.
    /// </summary>
    /// <remarks>
    /// Unreadable endpoints count as unmuted, the same fail-safe rule the mute-all actions
    /// apply (ADR decision D5).
    /// </remarks>
    public (string DeviceName, bool IsMuted)? GetMicrophoneMuteStateLive()
    {
        if (!AppConfigs.Configuration.MuteAllMicrophones)
            return GetMicrophoneMuteState(); // The single-target path already reads its endpoint live.

        var endpoints = GetActiveCaptureEndpoints();
        if (endpoints.Count == 0) return null;

        return (AllMicrophonesLabel, endpoints.All(endpoint => ReadEndpointMuted(endpoint) == true));
    }

    /// <summary>
    /// Toggles the mute state of the microphone
    /// </summary>
    /// <returns>Tuple with device name and mute state, null if no default microphone found or operation failed</returns>
    public (string DeviceName, bool IsMuted)? SetMicrophoneMuteState(string deviceId, bool muteState)
    {
        var result = _microphoneMuteToggler.SetMicrophoneMuteState(deviceId, muteState);
        if (result == null)
        {
            _errorEvents.Raise(new Exception("No mic found or unable to toggle mute state"));
        }
        return result;
    }

    /// <summary>
    /// Sets the mute state of the configured mute microphone, or the Windows default input.
    /// In mute-all mode it sets every active capture endpoint.
    /// </summary>
    /// <param name="muteState">The desired mute state</param>
    /// <returns>Tuple with device name and mute state, null if no default microphone found or operation failed</returns>
    public (string DeviceName, bool IsMuted)? SetMicrophoneMuteState(bool muteState)
    {
        if (AppConfigs.Configuration.MuteAllMicrophones)
            return SetAllMicrophonesMuteState(muteState);

        var result = _microphoneMuteToggler.SetConfiguredMuteState(muteState, GetConfiguredOrDefaultMuteDeviceId());
        if (result == null)
        {
            _errorEvents.Raise(new Exception("No mic found or unable to set mute state"));
        }
        return result;
    }

    #endregion

    #region Active device

    /// <summary>
    ///     Attempts to set active device to the specified name
    /// </summary>
    /// <param name="device"></param>
    public bool SetActiveDevice(DeviceInfo device)
    {
        try
        {
            return _deviceCyclerManager.SetAsDefault(device);
        }
        catch (Exception ex)
        {
            _errorEvents.Raise(ex);
        }

        return false;
    }

    /// <summary>
    ///     Cycles the active device to the next device. Returns true if succesfully switched (at least
    /// as far as we can tell), returns false if could not successfully switch. Throws NoDevicesException
    /// if there are no devices configured.
    /// </summary>
    public bool CycleActiveDevice(EDataFlow type)
    {
        try
        {
            return _deviceCyclerManager.CycleDevice(type);
        }
        catch (Exception exception)
        {
            _errorEvents.Raise(exception);
        }

        return false;
    }

    #endregion

    /// <summary>
    /// Marks the startup sequence complete: mute-banner reconciles that were suppressed
    /// during startup now run. Flipped at the exact pre-refactor point of InitializeMain.
    /// </summary>
    internal void MarkInitialized() => _initialized = true;

    /// <summary>
    /// Marks the model disposed: mute-banner reconciles are suppressed again, as before
    /// the refactor. Flipped by the façade's Dispose at the exact pre-refactor point.
    /// </summary>
    internal void MarkDeinitialized() => _initialized = false;

    /// <summary>
    /// Handles hotkey press events and performs the configured action for playback, recording, or mute hotkeys.
    /// </summary>
    /// <param name="sender">The event source.</param>
    /// <param name="e">Key press event data whose <c>HotKey</c> is checked; unrelated hotkeys are ignored.</param>
    internal void HandleHotkeyPress(object sender, WindowsAPIAdapter.KeyPressedEventArgs e)
    {
        if (e.HotKey != AppConfigs.Configuration.PlaybackHotKey
            && e.HotKey != AppConfigs.Configuration.RecordingHotKey
            && e.HotKey != AppConfigs.Configuration.MuteRecordingHotKey)
        {
            Log.Debug("Not the registered Hotkeys {hotkeys}", e.HotKey);
            return;
        }

        try
        {
            if (e.HotKey == AppConfigs.Configuration.PlaybackHotKey)
            {
                TelemetryService.AddBreadcrumb("hotkey", "PlaybackHotKey pressed");
                CycleActiveDevice(EDataFlow.eRender);
                TelemetryService.TrackPlaybackSwitch("hotkey");
            }
            else if (e.HotKey == AppConfigs.Configuration.RecordingHotKey)
            {
                TelemetryService.AddBreadcrumb("hotkey", "RecordingHotKey pressed");
                CycleActiveDevice(EDataFlow.eCapture);
                TelemetryService.TrackRecordingSwitch("hotkey");
            }
            else if (e.HotKey == AppConfigs.Configuration.MuteRecordingHotKey)
            {
                Log.Information("Mute hotkey pressed: {hotkey}", e.HotKey);
                TelemetryService.AddBreadcrumb("hotkey", "MuteRecordingHotKey pressed");
                var micResult = ToggleMicrophoneMute();
                if (micResult != null)
                {
                    TelemetryService.TrackMicMute("hotkey", micResult.Value.IsMuted);
                }
            }
        }
        catch (Exception ex)
        {
            _errorEvents.Raise(ex);
        }
    }
}
