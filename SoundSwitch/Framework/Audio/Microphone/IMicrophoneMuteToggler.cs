using System;

namespace SoundSwitch.Framework.Audio.Microphone;

/// <summary>
///     The per-endpoint mute operations the device service composes into the mute actions —
///     the single-device toggle as well as the mute-all loop. Extracted from
///     <see cref="MicrophoneMuteToggler" /> so tests can drive the mute-all semantics without
///     audio COM (the fake seam the ADR requires).
/// </summary>
public interface IMicrophoneMuteToggler
{
    /// <summary>
    ///     Toggle a specific recording endpoint, or the Windows default input when no ID is configured.
    /// </summary>
    /// <returns>Tuple with the device name and current mute state, null if couldn't interact with the microphone</returns>
    (string Name, bool MuteState)? ToggleMute(string deviceId);

    /// <summary>
    ///     Reads the mute state of a specific recording endpoint, or the Windows default input
    ///     when no ID is configured.
    /// </summary>
    /// <returns>Tuple with the device name and current mute state, null if the microphone couldn't be read</returns>
    (string Name, bool MuteState)? GetMuteState(string deviceId);

    /// <summary>
    ///     Set the mute state of the configured recording endpoint, or the Windows default input
    ///     when no ID is configured.
    /// </summary>
    /// <returns>Tuple with the device name and current mute state, null if couldn't interact with the microphone</returns>
    (string Name, bool MuteState)? SetConfiguredMuteState(bool muteState, string deviceId);

    /// <summary>
    ///     Set the mute state of one recording endpoint. This is the per-endpoint primitive the
    ///     mute-all action loops over.
    /// </summary>
    /// <returns>Tuple with the device name and current mute state, null if couldn't interact with the microphone</returns>
    (string Name, bool MuteState)? SetMicrophoneMuteState(string deviceId, bool muteState);
}
