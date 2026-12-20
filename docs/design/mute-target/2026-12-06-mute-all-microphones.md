# Mute-all microphones and single-device mute reliability

**Status:** Proposed
**Author:** Hermes (analysis) + OpenCode glm-5.3 (diagnosis round 1)
**Branch:** `feat/2647-mute-all-microphones`
**Base:** `origin/dev` (`a8bd662e`)
**Issue:** [#2647](https://github.com/Belphemur/SoundSwitch/issues/2647) - The mute button appears to no longer function and I'm not sure why
**Related:** `docs/design/tray-icon/2026-11-20-mic-mute-tray-icon.md` (mute-state icon semantics), `docs/design/communications-default/2026-11-19-new-install-comms-default.md` (communications default switching), `docs/design/architecture/2026-11-21-shared-mechanism-consolidation.md`

---

## 1. Problem

Two problems, one report.

### 1.1 Reliability: the mute action can mute an endpoint nobody is listening to

The mute action (hotkey `MuteRecordingHotKey`, tray double-click
`IconDoubleClickToggleMicrophoneMute`, IPC `MuteRequest`, CLI `MuteCommand`)
all funnel into `DeviceService.ToggleMicrophoneMute()`
(`SoundSwitch/Model/DeviceService.cs:398`) →
`MicrophoneMuteToggler.ToggleMute(deviceId)`
(`SoundSwitch/Framework/Audio/Microphone/MicrophoneMuteToggler.cs:41`), which
mutes exactly ONE endpoint: the configured `MuteRecordingDevice`, or — when
none is configured — the Windows **communications** default input
(`GetDefaultAudioDevice(EDataFlow.eCapture, ERole.eCommunications)`,
`DeviceService.cs:337`).

A user with several capture endpoints (two USB mics, a webcam mic, a headset)
who expects "the mute button" to silence *their microphone* gets:

- the notification "«mic» is now muted" naming the endpoint SoundSwitch
  actually muted, while
- the conferencing app (Discord/Teams) keeps capturing from a DIFFERENT
  endpoint — the console/multimedia default or an app-picked device.

The reporter's exact symptom: two microphones, neither muted in Discord/Teams,
while the notification claims success. (#2647)

### 1.2 Capability: no "mute everything" option

The mute-target dropdown
(`SoundSwitch/UI/Forms/Settings.cs:502 PopulateMuteTargetChoices()`) offers
"Windows default input" + one entry per capture device. There is no way to
silence all capture endpoints at once — the natural expectation when jumping
between apps that each picked a different mic.

## 2. Goals

1. A new **"All microphones"** choice in the mute-target dropdown; pressing the
   mute action in this mode silences every ACTIVE capture endpoint (and the
   same press unmutes them all when every endpoint is already muted).
2. **One notification per microphone remains**: muting N endpoints produces N
   notifications (one per endpoint), exactly like today's per-mic events —
   including for persistent banners (one banner per muted mic).
3. Single-device mute keeps working unchanged for users who selected a specific
   microphone or the default input.
4. IPC (`MuteRequest`), CLI (`MuteCommand`), hotkey and tray double-click all
   observe the same toggle-all semantics when the mode is selected.
5. Config schema change is backward compatible and migrated.

## 3. Non-goals

- No change to how Windows or conferencing apps pick their capture endpoint.
- No per-app mute (Windows "App volume and device preferences" is out of scope).
- No change to the five existing tray icon types or the mute-state icon's
  semantics beyond what's needed for mute-all (see 6.4).
- No "mute all but one" or per-app-group modes.

## 4. UX

Settings → Recording tab → **Microphone mute target** dropdown gains one entry
at the top of the device list:

| Entry | Behaviour |
|---|---|
| **All microphones** | The mute action applies to every ACTIVE capture endpoint. |
| *(existing entries unchanged)* | Windows default input + one per device, exactly as today. |

Notification behaviour in mute-all mode: every endpoint transition fires its
own notification. A single press that mutes 3 microphones shows 3
notifications naming each microphone. Persistent banners remain per-mic.

## 5. Investigation

### 5.1 What the symptom proves

The reporter *sees* "[x] microphone is now muted". That notification only fires
when the OS delivers a real endpoint-volume mute event:
`CachedAudioDeviceLister.cs:142-149` (`DeviceOnMuteVolumeChanged`) →
`DeviceService.cs:234-255` (`HandleMicrophoneMuteChanged`) →
`AppBootstrapper.cs:98-108`. Windows only fires that event when
`IAudioEndpointVolume::SetMute` actually flipped an endpoint's state. So the
mute machinery works and some endpoint really got muted — **the failure is
targeting**: the muted endpoint is not the one Discord/Teams capture. (A total
failure would instead surface the generic error toast from
`DeviceService.cs:401-405`, which the reporter did not report.)

### 5.2 Root cause: endpoint-selection divergence (ranked #1)

SoundSwitch mutes exactly ONE endpoint, chosen by: configured
`MuteRecordingDevice` → else the **communications-role** default
(`DeviceService.cs:311-342`, comms role hard-coded at `DeviceService.cs:337`).
Each app captures an endpoint chosen by a *different* chain: its own device
picker → Windows per-app assignment ("App volume and device preferences",
consulted before role defaults) → role default. With two microphones these
chains diverge easily, and the notification truthfully names the wrong
endpoint (`MicrophoneMuteToggler.cs:77` returns the FriendlyName of the
endpoint it actually muted).

Sub-mechanisms, all verified in the worktree:

| # | Sub-mechanism | Evidence |
|---|---|---|
| 1a | Comms-default fallback ≠ app's endpoint (no target configured; app picked its own device or Windows per-app assignment) | `DeviceService.cs:337`; the feature tooltip (`SettingsStrings.resx:658`) exists precisely because apps capture non-default endpoints |
| 1b | Sticky configured target after switching inputs (pinned by design, `DeviceService.cs:308-310`; dropdown shipped v7.4.0 `7b81213b`) | `Settings.cs:485-491`, `DeviceService.cs:311-324` |
| 1c | `ChangeCommunications=false` role split: the switcher sets console+multimedia only (`ADeviceCycler.cs:113-114`), leaving the comms default on an old endpoint that the mute then toggles | `ADeviceCycler.cs:111-131`; comms-default ADR (default flipped for NEW installs 2026-11-19 only) |

Other candidates ranked lower: multiple capture endpoints per physical mic
(#2, enumeration reality), stale/unresolvable configured target silently
falling back to comms default (#3, `DeviceService.cs:316-323`), activation
failure → generic error (#4, excluded by the symptom), software-volume
exclusive-mode capture (#5, exotic).

**Triage steps for the issue reply:** press mute, read the device name in the
notification, compare against (a) the device picked in Discord/Teams voice
settings, (b) the Windows Default Communication Device, (c) the pinned target
in the mute dropdown, (d) per-app assignments in Windows volume mixer. A
mismatch confirms #1 and identifies which sub-mechanism.

### 5.3 Per-mic notification plumbing already scales

Mute events flow per-endpoint today: `HandleMicrophoneMuteChanged`
(`DeviceService.cs:234`) raises `MuteNotificationPending` for EVERY capture
endpoint change; the banner-scope verdict (`IsMuteBannerInScope`,
`DeviceService.cs:347`) only limits BANNERS when `LimitMuteBannersToTarget` is
set; toast/sound notifications always report every microphone. Persistent
banners are keyed per mic id (`MicrophoneMuteBannerManager.
UpdateMicrophoneMuteState(microphoneId, name, isMuted)`,
`RetainPersistentMuteBanners(ids)`), so per-mic banners already scale to N
devices; the reconcile feed is `GetInScopeMutedMicrophones()`
(`DeviceService.cs:379`).

## 6. Design

### 6.1 Config

```csharp
// SoundSwitchConfiguration — new flag, no existing key changes meaning
public bool MuteAllMicrophones { get; set; }
```

- `MuteRecordingDevice` keeps its meaning (specific device target). The stored
  single target is kept DORMANT (not destroyed) when mute-all is on, so
  switching back restores it.
- "All microphones" = `MuteAllMicrophones == true`; selecting any device or
  the default choice clears the flag.
- Dropdown selection maps: `MuteTargetChoice(string Label, DeviceInfo Device, bool All)`.
- Surfaced via `SettingsService` + `IAppSettings` like
  `LimitMuteBannersToTarget` (`SettingsService.cs:74-82`), with a
  `MuteAllMicrophonesChanged` event that triggers `RefreshMicrophoneMuteBanners()`
  + `MuteTargetChanged` (mirrors the existing wiring in `DeviceService.cs:75-81`).
- Migration: none — additive boolean, absent field deserializes to `false`;
  booleans are always serialized on save (comms-default ADR §4.1 precedent).
  No auto-migration of users to mute-all (no behavior change without consent).
- Rejected alternatives: sentinel `DeviceInfo` with a magic id (would flow
  into `ResolveMuteTarget`'s healing/matching, `DeviceService.cs:283-304` —
  pollutes device identity); enum replacing the `DeviceInfo` snapshot
  (schema churn without benefit).

### 6.2 Toggle semantics (mute-all)

`DeviceService.ToggleMicrophoneMute()` branches when the mode is on (the
single seam — hotkey `DeviceService.cs:543-552`, tray
`IconDoubleClickToggleMicrophoneMute.cs:34`, IPC
`SoundSwitchApplicationContext.cs:135`, and CLI-via-IPC all inherit it):

- Collect ACTIVE capture endpoints from the lister
  (`GetDevices(EDataFlow.eCapture, EDeviceState.Active)`).
- If ANY endpoint is unmuted → set mute on ALL of them ("any-hot-is-hot").
- Else (all muted) → unmute ALL.
- Partial failure: log per endpoint, aggregate by re-read; only a zero-success
  press raises the existing error event.
- Return tuple stays `(string DeviceName, bool IsMuted)` = (localized "All
  microphones", all-muted) so telemetry/callers don't change.

### 6.3 Notification guarantee

No change to the event path: muting each endpoint fires `DeviceVolumeChanged`
→ `HandleMicrophoneMuteChanged` → `MuteNotificationPending` per endpoint, and
`AppBootstrapper.cs:98` forwards each one to
`NotificationManager.NotifyMuteChanged`. N endpoints muted → N notifications,
one per microphone. The guarantee is a test obligation, not new plumbing.

Banner scope (decision D3): under mute-all, ALL active capture endpoints are
in scope even when `LimitMuteBannersToTarget=true` — the user explicitly
opted into covering everything; suppressing non-target banners would hide
microphones they just muted. Code points: `IsMuteBannerInScope`
(`DeviceService.cs:347-352`) returns true under the flag;
`GetInScopeMutedMicrophones` (`DeviceService.cs:381`) uses `targetId=null`
under the flag. Persistent-banner click stays per-mic: clicking one banner
unmutes just that mic (`MicrophoneMuteBannerManager.cs:97`).

### 6.4 Tray icon mute state

`IconChangerMuteState` keys off `DefaultMicMuteChanged`, raised only for the
tracked mic (`IsTrackedMuteDevice`, `DeviceService.cs:240`). In mute-all mode:

- tracked mic definition widens: any ACTIVE capture endpoint (the icon shows
  "muted" only when EVERY active capture endpoint is muted; any unmuted
  endpoint shows the live glyph).
- Implementation: raise `DefaultMicMuteChanged` per endpoint in mute-all mode
  and let the icon state evaluate "all muted?" from the lister cache — keeps
  the icon single-source-of-truth in `DeviceService`.

### 6.5 Migration

No migration: new boolean defaults to `false`; existing configs deserialize
unchanged.

## 7. Telemetry

`TelemetryService.TrackMicMute` gains no new event type; mute-all presses
report one breadcrumb ("mute all") + the existing per-mic events unchanged.

## 8. Localization

| Key | English value |
|---|---|
| `mute.target.all` | `All microphones` |
| `mute.target.all.tooltip` | `The mute action applies to every connected microphone at once.` |

*(base `.resx` first per the localization convention; translation files may
follow.)*

## 9. Files touched

| File | Change |
|---|---|
| `SoundSwitch/Framework/Configuration/ISoundSwitchConfiguration.cs` + `SoundSwitchConfiguration.cs` | new `MuteAllMicrophones` flag |
| `SoundSwitch/Model/SettingsService.cs` (+ `IAppSettings`) | `MuteAllMicrophones` property + change event |
| `SoundSwitch/Model/DeviceService.cs` (+ `IDeviceService`) | toggle-all branch in `ToggleMicrophoneMute()`, tracked-mic widening for the tray icon, aggregate `GetMicrophoneMuteState` |
| `SoundSwitch/Framework/Audio/Microphone/MicrophoneMuteToggler.cs` | multi-endpoint mute-all helper (also: injectable in `DeviceService.cs:69` for tests) |
| `SoundSwitch/UI/Forms/Settings.cs` | dropdown "All microphones" choice + mapping (`Settings.cs:453-546`) |
| `SoundSwitch/Localization/SettingsStrings.resx` (+ translations) | `mute.target.all`, `mute.target.all.tooltip` |
| Tests (see §10) | config round-trip, toggle direction, per-mic guarantee, banner scope, icon aggregate |
| `website/src/**/*.md` + screenshot | documentation-sync (user-visible setting; note: the mute-target dropdown currently has NO website docs — document the whole dropdown) |
| `docs/design/mute-target/2026-12-06-mute-all-microphones.md` | this ADR |

## 10. Test plan

### Automated

| Fixture | New cases |
|---|---|
| `SoundSwitch.Tests/MuteTargetConfigurationTests.cs` | Legacy `{}` config → `MuteAllMicrophones == false`; round-trip `true`; flag + `MuteRecordingDevice` coexist (target preserved dormant); `Migrate()` idempotent on the flag |
| New `MuteAllMicrophonesTests` (DeviceService level, composed like `CompositionRootTests.ComposeDeviceService` + `FakeAudioDeviceLister`) | toggle direction (all unmuted → mute all; one unmuted → still mute all; all muted → unmute all); active-only enumeration; partial failure (one endpoint unreadable → others still muted); zero endpoints → error event; `IsMuteBannerInScope`/`GetInScopeMutedMicrophones` return all mics in scope under flag + `LimitMuteBannersToTarget=true`; `DefaultMicMuteChanged` raised for every endpoint under the flag. Requires injecting `MicrophoneMuteToggler` into `DeviceService` (currently constructed inline at `DeviceService.cs:69`) |
| `SoundSwitch.Tests/NotificationManagerMuteTests.cs` | N endpoint mute events → N `NotifyMuteChanged` (per-mic guarantee, incl. banner mode + flag); aggregate `GetMicrophoneMuteState` under the flag |
| `SoundSwitch.Tests/MicrophoneMuteBannerManagerTests.cs` | one persistent banner per muted endpoint under mute-all; `RetainPersistentMuteBanners` keeps all in-scope ids under the flag; banner click unmutes only that endpoint |
| `SoundSwitch.Tests/Fakes.cs` | `FakeDeviceService` implements the extended `IDeviceService`; optional `FakeMicrophoneMuteToggler` at the new seam |
| `SoundSwitch.Tests/IconChangerMuteStateTests.cs` | aggregate read under the flag → all-muted / any-unmuted glyphs |
| E2E | extend `tools/Test-MuteTargetEndToEnd.ps1`: select "All microphones", assert `mute -t` flips every active mic, per-mic banners, config backup/restore |

### Manual

1. `dotnet build SoundSwitch.sln -c Debug` on the VM.
2. Select "All microphones"; press the mute hotkey with 2+ capture devices —
   verify one notification per mic, all mics muted; press again — all unmuted.
3. Verify persistent banner mode: one banner per muted mic remains; clicking
   one banner unmutes only that mic.
4. Verify CLI `SoundSwitchCLI mute --toggle` and IPC `MuteRequest` parity.
5. Verify tray mute-state icon reflects "all muted" vs "any unmuted".
6. Reproduce #2647's shape: Discord with a specific device picked; confirm
   mute-all silences it even though the comms default is a different mic.

## 11. Decisions

| # | Decision | Rationale |
|---|---|---|
| D1 | New boolean `MuteAllMicrophones` alongside `MuteRecordingDevice` (not a sentinel device id) | keeps existing per-device config semantics untouched; a sentinel id would leak into `ResolveMuteTarget`'s healing/matching paths |
| D2 | Toggle-all loops ACTIVE capture endpoints through the existing per-endpoint mute path inside `DeviceService` | reuses the notification/event path unchanged (per-mic events fire naturally) — no new event plumbing; one seam serves hotkey/tray/IPC/CLI |
| D3 | While mute-all is selected, banner scope = all mics (`LimitMuteBannersToTarget` is overridden) | the owner requirement is one notification PER mic even for permanent ones; scope-limited banners would drop the per-mic guarantee the feature is about |
| D4 | Toggle direction: any-unmuted → mute-all; all-muted → unmute-all ("any-hot-is-hot") | matches user expectation of a single "silence everything" button; avoids a second hotkey |
| D5 | Tray icon in mute-all mode shows muted only when EVERY active capture endpoint is muted | complements the tray-icon ADR's rejection of "any muted" as ambiguous; "any unmuted = hot" is unambiguous and fail-safe |
| D6 | No auto-migration of existing users to mute-all | no behavior change without consent (comms-default ADR decision #2 rationale) |
| D7 | Aggregate name "All microphones" (localized) for CLI/IPC responses | keeps `MicrophoneStateResponse`/`MuteCommand` schemas unchanged |

## 12. Future work

- Per-app device assignment awareness (Windows volume mixer) — would let the
  single-device mute target follow the app instead of the role.
- Comms/console dual-default fallback for single-device mute.
- Mute-all honoring per-device exclusions (e.g. "never mute my studio mic").
- Hardware-mute state display sync (drivers that don't report mute events,
  NAudio #337).
