#nullable enable
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Model;
using SoundSwitch.Services;

namespace SoundSwitch.Framework.Audio
{
    /// <summary>
    /// The single "is this stored device usable by a cycle right now" predicate. It matches the
    /// stored <see cref="DeviceInfo"/> against the lister's active snapshot through
    /// <see cref="DeviceResolver.Resolve(DeviceInfo?, IAudioDeviceLister)"/> — the one shared
    /// matcher (exact id, then instance path, then unique name), the same principle the
    /// selected-device path uses. It deliberately does not re-implement matching: the switch /
    /// self-heal path also goes through <see cref="DeviceResolver"/>, but only when a pair is
    /// actually applied, so an id that changed on re-enumeration stays usable here and is healed
    /// there.
    /// </summary>
    public class DeviceUsability(IAudioDeviceLister audioDeviceLister)
    {
        /// <summary>
        /// Whether the device is currently active, so a cycle step can apply it.
        /// </summary>
        public bool IsUsable(DeviceInfo device) => DeviceResolver.Resolve(device, audioDeviceLister) != null;
    }
}
