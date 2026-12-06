# App Rules: cycle only to active devices (shared cycle core)

**Status:** Accepted — per owner directive, 2026-12-05 ("extract the cycler logic to be reusable for app rules too so we don't need to fix the same bug again and again, basically only cycle to active devices").
**Author:** Hermes
**Issue:** [Belphemur/SoundSwitch#2645](https://github.com/Belphemur/SoundSwitch/issues/2645) — "Cycle stops when the next device in an App Rule hotkey cycle is disconnected"
**Base:** `origin/dev`
**Branch:** `feat/2645-cycle-active-devices`

---

## TL;DR

App Rules let you bind a hotkey to an application and cycle that app's audio through a list of device pairs. Today, if the next pair in the list points at a device that is currently disconnected (a Bluetooth headset that is off, for example), the cycle gets permanently stuck on it: every hotkey press picks the same dead pair, can't apply it, and rewinds to try it again next press.

The fix: when a hotkey press lands on an unavailable pair, keep scanning forward through the list (wrapping around) and apply the next pair whose device is actually connected right now. Only if *nothing* in the list is available does the press do nothing — and tell the user so. The "how to walk a cycle skipping dead entries" logic is extracted into one small shared helper, so the main device cycler (tray hotkey cycling) and the app-rule pair cycling both use the same code instead of two copies that can drift.

## Context (root cause, file:line at `dev` tip)

The App Rule hotkey path is `AppSoundLockManager.ApplyRuleToRunningProcesses` (`SoundSwitch/Services/AppSoundLockManager.cs`):

1. `TakeNextPairIndex` (line ~727) reserves the cursor position `i` and stores `i+1` as the next position — **before** knowing whether pair `i` is applicable.
2. `CanApplyPair(pair)` (line ~719) checks whether at least one side of the pair resolves to a live device (exact id → instance path → unique name, via `DeviceResolver.Resolve`).
3. If it doesn't resolve, the press returns and `RevertPairIndex` (line ~737) rewinds the cursor to `i`.

With a dead device at position `i`, every press takes `i`, fails, rewinds to `i`. The cycle can never move past the dead entry until the device is plugged back in — exactly the reported "cycle gets stuck on the disconnected device".

The **default** cycling path does not have this bug because it filters at the source: `DeviceCyclerAll.GetDevices` queries Windows with `EDeviceState.Active`, and `DeviceCyclerAvailable.GetDevices` intersects the user's selection with the active device list (`DeviceService.AvailablePlaybackDevices`). Its per-press algorithm (`ADeviceCycler.GetNextDevice`, ring-advance from the current default) never sees a dead entry.

So the same "move to the next entry of a cycle" knowledge exists in two shapes: one source-filtered, one entry-checked-and-rewound. The second shape is the broken one.

## Decision

The trade-offs below are recorded in the DRY > SOLID > KISS order the repo mandates.

### D1 — One cycle-walking core (DRY)

New helper in `SoundSwitch.Common.Framework.Audio.Device`:

```csharp
/// Walks an ordered cycle and returns the index of the next entry that is usable now.
/// Scans forward from startIndex (exclusive), wrapping at the end.
/// Returns null when no entry is usable.
public static class CycleSelector
{
    public static int? NextUsableIndex<T>(IReadOnlyList<T> cycle, int startIndex, Func<T, bool> isUsable);
}
```

- `ADeviceCycler.GetNextDevice` delegates to it. For the default cycler the candidate list is already Active-filtered, so `isUsable` is `true` for every entry and the helper reproduces today's ring-advance behavior bit-for-bit (`SkipWhile(...).Skip(1).FirstOrDefault() ?? audioDevices[0]` is exactly "scan forward from current+1, wrap").
- `AppSoundLockManager` calls it with `CanApplyPair` as the predicate, over `rule.DevicePairs`.

One source of truth for the "cycle only moves to a usable entry" rule; no second copy to drift.

### D2 — Hotkey path: skip unavailable pairs, apply the first usable one

`ApplyRuleToRunningProcesses` new flow:

1. Build the process match list first (unchanged order — "nothing running" still wins over "device unavailable" and keeps its `NotifyAppRuleNoProcess` message).
2. `CycleSelector.NextUsableIndex(pairs, cursor - 1, CanApplyPair)` — the walker scans *after* its argument, so `cursor - 1` makes it start at the stored cursor (the pair to apply next). On a fresh rule the cursor is `0`, so the first press starts at pair `0`.
3. No usable pair → the cursor does not move; notify the user (D4); log.
4. Usable pair at `j` → store the cursor as `(j+1) % pairs.Count` immediately after the usability check, then apply the pair to every matched process (unchanged switch path, unchanged per-role skip when only one side of the pair resolves). Storing before the per-process application is what makes a no-op or partly failing switch still advance the cycle (D5).

### D3 — Dead machinery removed (KISS)

`RevertPairIndex` is deleted: the cursor is only ever advanced *after* the usability check, so there is nothing to rewind. `TakeNextPairIndex` collapses into a plain read of the stored cursor. This deletes the advance-then-rewind dance that caused the bug rather than patching around it.

### D4 — Feedback when the whole cycle is unavailable (SOLID: fail loud, not silent)

New notification `NotifyAppRuleNoDevice(AppSoundRule rule)` on `INotification` (implemented by `NotificationNone`, `NotificationWindows`, `NotificationBanner` like `NotifyAppRuleNoProcess`), raised when a hotkey press finds no usable pair. The existing `NotifyAppRuleNoProcess` ("app not running") is misleading here — the app *is* running, the devices are not. User-facing string goes into the localization `.resx` resources.

### D5 — Cursor semantics on a no-op switch (owner-vetoable)

If the pair passed the usability check but the per-process switch reported no change (already applied, or a rare race between check and switch), the cursor still advances — same as the current success path, which also advances on already-applied presses so the banner can tell the user "you are on pair N". No rewind on that path.

## Consequences

- A hotkey cycle survives a disconnected device: the press applies the next available pair; when the Bluetooth headset comes back, it re-enters the cycle at its position naturally.
- The default cycler's behavior is unchanged (verified by its existing tests) but now shares the walking code, so a future bug in cycle-walking is fixed once.
- The stored rule data (`AppSoundRule.DevicePairs`) and the settings UI are untouched: this is engine-only plus one notification string.
- No persistence change: the pair cursor remains in-memory per rule, reset on restart (as documented in the 2026-10-22 ADR §6.3).

## Non-goals

- No UI change to the pair editor.
- No auto-retry or re-apply timer when devices come back; the next hotkey press handles it.
- No per-pair "disabled" toggle; availability is decided by device presence only.
- No change to automatic-mode rules (single pair; the existing self-heal + skip-log behavior stays).

## Owner-vetoable calls (decided here, veto reopens only that fork)

1. **D4 adds one new notification method** rather than reusing the no-process message — cost: 3 small implementations + one localized string; benefit: correct message.
2. **Shared helper lives in `SoundSwitch.Common`** (where `DeviceInfo`/device matching already live) rather than a new Framework project — cost: none; both consumers already reference Common.
3. **D5's advance-on-no-op semantics** — cost: a transiently-failing switch advances the cursor; benefit: no rewind machinery to reintroduce.

## Gates

- `dotnet build SoundSwitch.sln -c Release` clean.
- New unit tests pin: skip-over-dead-pair (the #2645 scenario), wrap-around, none-usable, cursor unchanged when nothing usable, and `CycleSelector` matching `ADeviceCycler`'s previous ring behavior.
- Full `SoundSwitch.Tests` run; the two documented environment-only ssh failures are acceptable.
